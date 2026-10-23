using Restaurant.Inventory.Entities;
using Restaurant.Inventory.Services;
using Restaurant.Order.Etos;
using System;
using System.Linq;
using System.Threading.Tasks;
using Volo.Abp.DependencyInjection;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.EventBus;

namespace Restaurant.Inventory.EventHandlers;

/// <summary>
/// Açık satırın tüketim tanımlarını sipariş UoW'si içinde dondurur. Plan satırın açıldığı tarafta kalır;
/// başka bir tarafa taşınmaz.
/// </summary>
[Restaurant.Shared.Sync.ReplayBehaviorAttribute(Restaurant.Shared.Sync.ReplayBehavior.Preserve)]
public class OrderLineAddedEventHandler : ILocalEventHandler<OrderLineAddedEto>, ITransientDependency
{
    private readonly ProductConsumptionResolver _resolver;
    private readonly IRepository<OrderLineConsumptionPlan, Guid> _repository;

    public OrderLineAddedEventHandler(
        ProductConsumptionResolver resolver,
        IRepository<OrderLineConsumptionPlan, Guid> repository)
    {
        _resolver = resolver;
        _repository = repository;
    }

    /// <summary>Plan her kiracıda, her satır için dondurulur; açıp kapatan ayar yoktur.</summary>
    public async Task HandleEventAsync(OrderLineAddedEto eventData)
    {
        if (await _repository.AnyAsync(x =>
                x.OrderId == eventData.OrderId && x.OrderLineId == eventData.OrderLineId))
        {
            return;
        }

        var resolved = await _resolver.ResolvePlanAsync(new ProductConsumptionRequest
        {
            ProductVariantId = eventData.ProductVariantId,
            OrganizationUnitId = eventData.OrganizationUnitId,
            SelectedModifierOptionIds = eventData.SelectedModifierOptionIds
        });

        var plan = new OrderLineConsumptionPlan(
            Guid.NewGuid(),
            eventData.OrganizationUnitId,
            eventData.OrderId,
            eventData.OrderLineId,
            eventData.ProductVariantId,
            resolved.RecipeBindings.ToList(),
            resolved.Requirements.Select(x => (x.Key, x.Value.Quantity, x.Value.UnitCode)).ToList());

        await _repository.InsertAsync(plan, autoSave: true);
    }
}
