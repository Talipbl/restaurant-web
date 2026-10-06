using Restaurant.Inventory.Entities;
using Restaurant.Inventory.Services;
using Restaurant.Order.Etos;
using Restaurant.Shared.Sync;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using Volo.Abp;
using Volo.Abp.DependencyInjection;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.EventBus;
using Volo.Abp.Settings;

namespace Restaurant.Inventory.EventHandlers;

/// <summary>
/// REST-327 açık satırın tüketim tanımlarını sipariş UoW'si içinde dondurur.
///
/// <para>
/// Replay (spec 0003, CB-6): plan bulutta yeniden çözülmez. Kutu dondurduğu planı komuta eklenti
/// olarak yazar; bulut aynı planı kendi satır kimliğiyle kaydeder. Yeniden çözseydi, kesinti sırasında
/// yayınlanan reçete sürümüyle düşerdi (BR-7 ihlali) ve iki tarafın düştüğü miktar ayrışırdı.
/// Eklenti taşımayan (güncellenmemiş kutudan gelen) komutta bugünkü gibi çözülür (CB-6b).
/// </para>
/// </summary>
[Restaurant.Shared.Sync.ReplayBehaviorAttribute(Restaurant.Shared.Sync.ReplayBehavior.Preserve)]
public class OrderLineAddedEventHandler : ILocalEventHandler<OrderLineAddedEto>, ITransientDependency
{
    private readonly ProductConsumptionResolver _resolver;
    private readonly IRepository<OrderLineConsumptionPlan, Guid> _repository;
    private readonly ISettingProvider _settingProvider;

    public OrderLineAddedEventHandler(
        ProductConsumptionResolver resolver,
        IRepository<OrderLineConsumptionPlan, Guid> repository,
        ISettingProvider settingProvider)
    {
        _resolver = resolver;
        _repository = repository;
        _settingProvider = settingProvider;
    }

    /// <summary>Kutudan buluta taşınan plan eklentisinin anahtarı.</summary>
    public const string PlanAttachmentKey = "inventory.orderLineConsumptionPlans";

    public async Task HandleEventAsync(OrderLineAddedEto eventData)
    {
        if (!await _settingProvider.GetAsync<bool>(
                Restaurant.Inventory.Settings.InventorySettings.CaptureFrozenConsumptionPlans))
        {
            return;
        }

        // Eklenti satır sırasıyla tüketilir; idempotency kontrolünden ÖNCE alınır ki atlanan bir
        // satır sonraki satırın planını kaydırmasın.
        var carried = TakeCarriedPlan(eventData);

        if (await _repository.AnyAsync(x =>
                x.OrderId == eventData.OrderId && x.OrderLineId == eventData.OrderLineId))
        {
            return;
        }

        IReadOnlyList<(Guid RecipeId, int VersionNumber)> bindings;
        IReadOnlyList<(Guid IngredientDefinitionId, decimal Quantity, string UnitCode)> requirements;

        if (carried != null)
        {
            bindings = carried.RecipeBindings.Select(x => (x.RecipeId, x.VersionNumber)).ToList();
            requirements = carried.Requirements.Select(x => (x.IngredientDefinitionId, x.Quantity, x.UnitCode)).ToList();
        }
        else
        {
            var resolved = await _resolver.ResolvePlanAsync(new ProductConsumptionRequest
            {
                ProductVariantId = eventData.ProductVariantId,
                OrganizationUnitId = eventData.OrganizationUnitId,
                SelectedModifierOptionIds = eventData.SelectedModifierOptionIds
            });
            bindings = resolved.RecipeBindings.ToList();
            requirements = resolved.Requirements.Select(x => (x.Key, x.Value.Quantity, x.Value.UnitCode)).ToList();
        }

        var plan = new OrderLineConsumptionPlan(
            Guid.NewGuid(),
            eventData.OrganizationUnitId,
            eventData.OrderId,
            eventData.OrderLineId,
            eventData.ProductVariantId,
            bindings,
            requirements);

        await _repository.InsertAsync(plan, autoSave: true);

        // Kutuda komut kaydedilirken yüke girer; bulutta ve kutu dışında hiçbir şey yapmaz.
        ReplayContext.Attach(PlanAttachmentKey, JsonSerializer.SerializeToElement(new CarriedPlan(
            eventData.ProductVariantId,
            bindings.Select(x => new CarriedRecipeBinding(x.RecipeId, x.VersionNumber)).ToList(),
            requirements.Select(x => new CarriedRequirement(x.IngredientDefinitionId, x.Quantity, x.UnitCode)).ToList()),
            JsonOptions));
    }

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    private static CarriedPlan? TakeCarriedPlan(OrderLineAddedEto eventData)
    {
        if (!ReplayContext.TryTakeAttachment(PlanAttachmentKey, out var element))
        {
            return null;
        }

        var carried = element.Deserialize<CarriedPlan>(JsonOptions)
            ?? throw new BusinessException(InventoryErrorCodes.ReplayConsumptionPlanMismatch)
                .WithData("ExpectedProductVariantId", eventData.ProductVariantId)
                .WithData("CarriedProductVariantId", "null");

        if (carried.ProductVariantId != eventData.ProductVariantId)
        {
            throw new BusinessException(InventoryErrorCodes.ReplayConsumptionPlanMismatch)
                .WithData("ExpectedProductVariantId", eventData.ProductVariantId)
                .WithData("CarriedProductVariantId", carried.ProductVariantId);
        }

        // Plan artık bulutun kendi kataloğundan değil kutudan geliyor: hatalı ya da ele geçirilmiş bir
        // kutunun eksi miktarla stoğu "satış" adı altında artırmasına izin verilmez.
        var reason = carried.Requirements == null || carried.RecipeBindings == null ? "MissingList"
            : carried.Requirements.Any(x => x.IngredientDefinitionId == Guid.Empty) ? "EmptyIngredientDefinition"
            : carried.Requirements.Any(x => x.Quantity <= 0) ? "NonPositiveQuantity"
            : carried.Requirements.Any(x => string.IsNullOrWhiteSpace(x.UnitCode)) ? "EmptyUnit"
            : null;
        if (reason != null)
        {
            throw new BusinessException(InventoryErrorCodes.ReplayConsumptionPlanInvalid)
                .WithData("ProductVariantId", eventData.ProductVariantId)
                .WithData("Reason", reason);
        }

        return carried;
    }

    internal sealed record CarriedPlan(
        Guid ProductVariantId,
        List<CarriedRecipeBinding> RecipeBindings,
        List<CarriedRequirement> Requirements);

    internal sealed record CarriedRecipeBinding(Guid RecipeId, int VersionNumber);

    internal sealed record CarriedRequirement(Guid IngredientDefinitionId, decimal Quantity, string UnitCode);
}
