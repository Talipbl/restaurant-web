using Restaurant.Inventory.Entities;
using Restaurant.Inventory.EventHandlers;
using Restaurant.Order.Etos;
using Restaurant.Products.Entities;
using Restaurant.Recipes;
using Shouldly;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.MultiTenancy;
using Volo.Abp.SettingManagement;
using Volo.Abp.Settings;
using Xunit;

namespace Restaurant.Inventory.Tests.EventHandlers;

/// <summary>
/// Satır eklenirken tüketimin dondurulması ve satışta bu planın kullanılması her kiracıda her zaman
/// çalışır; açıp kapatan iki ayar kaldırıldı (R16). Sınama, planın dondurulmasından sonra reçetenin
/// değişmesidir: ateşlemede güncel reçete değil dondurulmuş miktar düşülür.
/// </summary>
public class FrozenConsumptionPlanAlwaysOn_Tests : InventoryIntegrationTestBase
{
    /// <summary>Kaldırılan ayarların adları; sahadaki eski satırlar bu adlarla durur.</summary>
    private const string RemovedCaptureSettingName = "Inventory.CaptureFrozenConsumptionPlans";
    private const string RemovedUseSettingName = "Inventory.UseFrozenConsumptionPlans";

    private readonly OrderLineAddedEventHandler _addedHandler;
    private readonly OrderLineFiredEventHandler _firedHandler;
    private readonly IRepository<Recipe, Guid> _recipeRepository;
    private readonly IRepository<IngredientDefinition, Guid> _definitionRepository;
    private readonly IRepository<Ingredient, Guid> _ingredientRepository;
    private readonly IRepository<Product, Guid> _productRepository;
    private readonly IRepository<ProductVariant, Guid> _productVariantRepository;
    private readonly IRepository<OrderLineConsumptionPlan, Guid> _consumptionPlanRepository;
    private readonly ISettingRepository _settingRepository;
    private readonly ICurrentTenant _currentTenant;

    public FrozenConsumptionPlanAlwaysOn_Tests()
    {
        _addedHandler = GetRequiredService<OrderLineAddedEventHandler>();
        _firedHandler = GetRequiredService<OrderLineFiredEventHandler>();
        _recipeRepository = GetRequiredService<IRepository<Recipe, Guid>>();
        _definitionRepository = GetRequiredService<IRepository<IngredientDefinition, Guid>>();
        _ingredientRepository = GetRequiredService<IRepository<Ingredient, Guid>>();
        _productRepository = GetRequiredService<IRepository<Product, Guid>>();
        _productVariantRepository = GetRequiredService<IRepository<ProductVariant, Guid>>();
        _consumptionPlanRepository = GetRequiredService<IRepository<OrderLineConsumptionPlan, Guid>>();
        _settingRepository = GetRequiredService<ISettingRepository>();
        _currentTenant = GetRequiredService<ICurrentTenant>();
    }

    /// <summary>Hiç ayar satırı olmayan kiracıda satır eklenince plan dondurulur ve satışta kullanılır (AC-27).</summary>
    [Fact]
    public async Task Should_Freeze_Plan_When_No_Setting_Row_Exists()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            (await _settingRepository.GetListAsync()).ShouldNotContain(x =>
                x.Name == RemovedCaptureSettingName || x.Name == RemovedUseSettingName);
        });

        await ShouldFreezeAndConsumeFrozenQuantityAsync();
    }

    /// <summary>
    /// Kaldırılan iki ayar veritabanında "kapalı" yazılı kalmış kiracıda da plan dondurulur ve satışta
    /// kullanılır (AC-28). Satırlar ayar yöneticisi değil depo üzerinden yazılır: tanımı kalkan ayar
    /// yöneticiden yazılamaz, sahada ise satır önceki sürümden kalmıştır.
    /// </summary>
    [Fact]
    public async Task Should_Freeze_And_Use_Plan_When_Setting_Row_Is_False()
    {
        var tenantKey = _currentTenant.Id?.ToString();
        await WithUnitOfWorkAsync(async () =>
        {
            foreach (var name in new[] { RemovedCaptureSettingName, RemovedUseSettingName })
            {
                await _settingRepository.InsertAsync(
                    new Setting(Guid.NewGuid(), name, "false", TenantSettingValueProvider.ProviderName, tenantKey),
                    autoSave: true);
                await _settingRepository.InsertAsync(
                    new Setting(Guid.NewGuid(), name, "false", GlobalSettingValueProvider.ProviderName, null),
                    autoSave: true);
            }
        });

        await ShouldFreezeAndConsumeFrozenQuantityAsync();

        // Satırlar gerçekten tabloda: test, satır yokken geçen bir test değil.
        await WithUnitOfWorkAsync(async () =>
        {
            var rows = (await _settingRepository.GetListAsync())
                .Where(x => x.Name == RemovedCaptureSettingName || x.Name == RemovedUseSettingName)
                .ToList();
            rows.Count.ShouldBe(4);
            rows.ShouldAllBe(x => x.Value == "false");
        });
    }

    private async Task ShouldFreezeAndConsumeFrozenQuantityAsync()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var branchId = Guid.NewGuid();
            var orderId = Guid.NewGuid();
            var productVariantId = await CreateProductAsync();
            var definition = await CreateDefinitionAsync();
            await CreateStockAsync(definition.Id, branchId, initialStock: 100m);
            var recipe = new Recipe(Guid.NewGuid(), productVariantId, portionSize: 1);
            recipe.AddItem(definition.Id, 2m, "kg");
            await _recipeRepository.InsertAsync(recipe, autoSave: true);

            await _addedHandler.HandleEventAsync(new OrderLineAddedEto
            {
                OrderId = orderId,
                OrganizationUnitId = branchId,
                OrderLineId = 31,
                ProductVariantId = productVariantId
            });

            var plan = await _consumptionPlanRepository.FindAsync(
                x => x.OrderId == orderId && x.OrderLineId == 31,
                includeDetails: true);
            plan.ShouldNotBeNull();
            plan.Requirements.Single().Quantity.ShouldBe(2m);

            // Satır eklendikten sonra reçete 2 kg'dan 7 kg'a değişiyor.
            recipe.UpdateItem(definition.Id, 7m);
            await _recipeRepository.UpdateAsync(recipe, autoSave: true);

            await _firedHandler.HandleEventAsync(new OrderLineFiredEto
            {
                OrderId = orderId,
                OrganizationUnitId = branchId,
                OrderNumber = "00001-20261022-0031",
                FiredAt = DateTime.Now,
                Lines = new List<FiredOrderLineEto>
                {
                    new() { OrderLineId = 31, ProductVariantId = productVariantId, Quantity = 3m }
                }
            });

            var stock = (await _ingredientRepository.GetListAsync(x =>
                x.IngredientDefinitionId == definition.Id && x.OrganizationUnitId == branchId)).Single();
            stock.CurrentStock.ShouldBe(94m); // 3 x donmuş 2 kg; güncel 7 kg değil.
        });
    }

    private async Task<IngredientDefinition> CreateDefinitionAsync()
    {
        var definition = new IngredientDefinition(
            Guid.NewGuid(),
            $"Ingredient-{Guid.NewGuid():N}",
            $"ING-{Guid.NewGuid():N}".Substring(0, 15),
            new UnitOfMeasure("kg", "Kilogram", UnitType.Weight));
        return await _definitionRepository.InsertAsync(definition, autoSave: true);
    }

    private async Task CreateStockAsync(Guid definitionId, Guid organizationUnitId, decimal initialStock)
    {
        var ingredient = new Ingredient(Guid.NewGuid(), definitionId, unitCost: 10m)
        {
            OrganizationUnitId = organizationUnitId
        };
        ingredient.AdjustStock(initialStock, "Initial stock for test");
        await _ingredientRepository.InsertAsync(ingredient, autoSave: true);
    }

    private async Task<Guid> CreateProductAsync()
    {
        var product = new Product(
            Guid.NewGuid(),
            $"Product-{Guid.NewGuid():N}",
            $"PRD-{Guid.NewGuid():N}".Substring(0, 15),
            Guid.NewGuid());
        await _productRepository.InsertAsync(product, autoSave: true);

        var variant = new ProductVariant(
            Guid.NewGuid(), product.Id, name: null,
            $"VAR-{Guid.NewGuid():N}".Substring(0, 15),
            price: 10m, unit: "pcs", currency: "TRY", isDefault: true);
        await _productVariantRepository.InsertAsync(variant, autoSave: true);
        return variant.Id;
    }
}
