using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Restaurant.Inventory.Entities;
using Restaurant.Inventory.Services;
using Restaurant.Inventory.Settings;
using Restaurant.Shared.Data;
using Shouldly;
using Volo.Abp;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.SettingManagement;
using Xunit;

namespace Restaurant.Inventory.Tests.DomainServices;

/// <summary>
/// InventoryManager'daki ConsumeStockAsync/AddStockAsync/GetLowStockIngredientsAsync metotları
/// tam işlevsel, ancak hiçbir AppService/Controller bunları dışarı açmıyor - bu yüzden sistemde
/// stok girişi/çıkışı için API üzerinden erişilebilir bir yol yok. Bu testler yine de domain
/// servisin kendi doğruluğunu (ve bilinen hesaplama hatasını) doğruluyor.
/// </summary>
public class InventoryManager_Tests : InventoryIntegrationTestBase
{
    private readonly InventoryManager _inventoryManager;
    private readonly IRepository<Ingredient, Guid> _ingredientRepository;
    private readonly IRepository<IngredientDefinition, Guid> _definitionRepository;
    private readonly ICurrentOrganizationUnit _currentOu;
    private readonly ISettingManager _settingManager;

    public InventoryManager_Tests()
    {
        _inventoryManager = GetRequiredService<InventoryManager>();
        _ingredientRepository = GetRequiredService<IRepository<Ingredient, Guid>>();
        _definitionRepository = GetRequiredService<IRepository<IngredientDefinition, Guid>>();
        _currentOu = GetRequiredService<ICurrentOrganizationUnit>();
        _settingManager = GetRequiredService<ISettingManager>();
    }

    [Fact]
    public async Task Should_Add_Stock_And_Create_Transaction()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var ingredient = await CreateTestIngredientAsync(initialStock: 0, unitCost: 10m);

            var transaction = await _inventoryManager.AddStockAsync(
                ingredient.Id, quantity: 50, unitCode: "kg", type: StockTransactionType.Purchase);

            transaction.Quantity.ShouldBe(50m);

            var reloaded = await _ingredientRepository.GetAsync(ingredient.Id);
            reloaded.CurrentStock.ShouldBe(50m);
        });
    }

    [Fact]
    public async Task Should_Set_OrganizationUnitId_On_Transaction_From_Ingredient()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var organizationUnitId = Guid.NewGuid();
            var ingredient = await CreateTestIngredientAsync(initialStock: 100, unitCost: 10m, organizationUnitId: organizationUnitId);

            var addTransaction = await _inventoryManager.AddStockAsync(
                ingredient.Id, quantity: 50, unitCode: "kg", type: StockTransactionType.Purchase);

            addTransaction.OrganizationUnitId.ShouldBe(organizationUnitId);

            var consumeTransaction = await _inventoryManager.ConsumeStockAsync(
                ingredient.Id, quantity: 30, unitCode: "kg", type: StockTransactionType.Sale);

            consumeTransaction.OrganizationUnitId.ShouldBe(organizationUnitId);
        });
    }

    [Fact]
    public async Task Should_Consume_Stock_And_Create_Transaction()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var ingredient = await CreateTestIngredientAsync(initialStock: 100, unitCost: 10m);

            var transaction = await _inventoryManager.ConsumeStockAsync(
                ingredient.Id, quantity: 30, unitCode: "kg", type: StockTransactionType.Sale);

            transaction.Quantity.ShouldBe(-30m);

            var reloaded = await _ingredientRepository.GetAsync(ingredient.Id);
            reloaded.CurrentStock.ShouldBe(70m);
        });
    }

    [Fact]
    public async Task Should_Throw_When_Consuming_More_Than_Available_Stock()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var ingredient = await CreateTestIngredientAsync(initialStock: 10, unitCost: 10m);

            var exception = await Assert.ThrowsAsync<BusinessException>(async () =>
            {
                await _inventoryManager.ConsumeStockAsync(
                    ingredient.Id, quantity: 20, unitCode: "kg", type: StockTransactionType.Sale);
            });

            exception.Code.ShouldBe("Inventory:InsufficientStock");
        });
    }

    /// <summary>
    /// REST-74: InventorySettings.AllowNegativeStock "true" iken ConsumeStockAsync artık
    /// InsufficientStock fırlatmıyor, stok negatife düşebiliyor.
    /// </summary>
    [Fact]
    public async Task Should_Allow_Negative_Stock_When_Setting_Enabled()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            await _settingManager.SetForCurrentTenantAsync(InventorySettings.AllowNegativeStock, "true");
        });

        try
        {
            await WithUnitOfWorkAsync(async () =>
            {
                var ingredient = await CreateTestIngredientAsync(initialStock: 10, unitCost: 10m);

                var transaction = await _inventoryManager.ConsumeStockAsync(
                    ingredient.Id, quantity: 30, unitCode: "kg", type: StockTransactionType.Sale);

                transaction.Quantity.ShouldBe(-30m);

                var reloaded = await _ingredientRepository.GetAsync(ingredient.Id);
                reloaded.CurrentStock.ShouldBe(-20m);
            });
        }
        finally
        {
            await WithUnitOfWorkAsync(async () =>
            {
                await _settingManager.SetForCurrentTenantAsync(InventorySettings.AllowNegativeStock, "false");
            });
        }
    }

    [Fact]
    public async Task Should_Get_Low_Stock_Ingredients()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var lowStock = await CreateTestIngredientAsync(initialStock: 5, unitCost: 1m, reorderPoint: 10);
            await CreateTestIngredientAsync(initialStock: 50, unitCost: 1m, reorderPoint: 10);

            var result = await _inventoryManager.GetLowStockIngredientsAsync();

            result.ShouldContain(i => i.Id == lowStock.Id);
        });
    }

    /// <summary>
    /// AddStockAsync sırasında: önce ingredient.AdjustStock(quantityInBase, ...) çağrılıp
    /// CurrentStock GÜNCELLENİYOR, ardından ağırlıklı ortalama maliyet
    /// totalValue = (CurrentStock * UnitCost) + (quantityInBase * yeniMaliyet) formülüyle
    /// hesaplanıyor. Bu noktada CurrentStock zaten yeni miktarı İÇERDİĞİNDEN quantityInBase
    /// iki kez sayılıyor ve yeni birim maliyet olması gerekenden yüksek çıkıyor.
    ///
    /// Doğru hesap: (100*10 + 50*20) / 150 = 13.33
    /// Buggy hesap: ((100+50)*10 + 50*20) / 150 = 16.67
    ///
    /// Bu test şu anki kodda BAŞARISIZ olması beklenir.
    /// </summary>
    [Fact]
    public async Task Should_Calculate_Weighted_Average_Cost_Correctly_On_Purchase()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var ingredient = await CreateTestIngredientAsync(initialStock: 100, unitCost: 10m);

            await _inventoryManager.AddStockAsync(
                ingredient.Id,
                quantity: 50,
                unitCode: "kg",
                type: StockTransactionType.Purchase,
                unitCost: 20m);

            var reloaded = await _ingredientRepository.GetAsync(ingredient.Id);
            Math.Round(reloaded.UnitCost, 2).ShouldBe(13.33m);
        });
    }

    #region GetOrCreateIngredientAsync (Madde 4)

    [Fact]
    public async Task Should_Create_Zero_Stock_Ingredient_When_Definition_Not_Yet_Stocked_In_Branch()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var organizationUnitId = Guid.NewGuid();
            _currentOu.Change(organizationUnitId);

            var definition = await CreateTestDefinitionAsync();

            var ingredient = await _inventoryManager.GetOrCreateIngredientAsync(definition.Id);

            ingredient.IngredientDefinitionId.ShouldBe(definition.Id);
            ingredient.OrganizationUnitId.ShouldBe(organizationUnitId);
            ingredient.CurrentStock.ShouldBe(0m);
        });
    }

    [Fact]
    public async Task Should_Reuse_Existing_Ingredient_When_Already_Stocked_In_Branch()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var organizationUnitId = Guid.NewGuid();
            _currentOu.Change(organizationUnitId);

            var existing = await CreateTestIngredientAsync(initialStock: 42, unitCost: 5m, organizationUnitId: organizationUnitId);

            var resolved = await _inventoryManager.GetOrCreateIngredientAsync(existing.IngredientDefinitionId);

            resolved.Id.ShouldBe(existing.Id);
            resolved.CurrentStock.ShouldBe(42m);
        });
    }

    [Fact]
    public async Task Should_Throw_When_No_Current_OrganizationUnit_Selected()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            _currentOu.Change(null);
            var definition = await CreateTestDefinitionAsync();

            var exception = await Assert.ThrowsAsync<BusinessException>(async () =>
            {
                await _inventoryManager.GetOrCreateIngredientAsync(definition.Id);
            });

            exception.Code.ShouldBe("Shared:OrganizationUnit:CurrentNotSelected");
        });
    }

    [Fact]
    public async Task Should_Throw_When_IngredientDefinition_Does_Not_Exist()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            _currentOu.Change(Guid.NewGuid());

            var exception = await Assert.ThrowsAsync<BusinessException>(async () =>
            {
                await _inventoryManager.GetOrCreateIngredientAsync(Guid.NewGuid());
            });

            exception.Code.ShouldBe("Inventory:IngredientDefinitionNotFound");
        });
    }

    /// <summary>
    /// Auto-oluşturma tüm işlem tiplerinde çalışır, ama sıfır stoklu bir kayıttan tüketim
    /// (Sale/Waste) doğal olarak InsufficientStock ile reddedilir - stoklanmamış bir malzemeden
    /// satış/fire yapılamaz. Şubede stok açmak için önce Purchase/Return/pozitif Adjustment gerekir.
    /// </summary>
    [Fact]
    public async Task Should_Reject_Consumption_From_Auto_Created_Zero_Stock_Ingredient()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            _currentOu.Change(Guid.NewGuid());
            var definition = await CreateTestDefinitionAsync();

            var ingredient = await _inventoryManager.GetOrCreateIngredientAsync(definition.Id);

            var exception = await Assert.ThrowsAsync<BusinessException>(async () =>
            {
                await _inventoryManager.ConsumeStockAsync(
                    ingredient.Id, quantity: 5, unitCode: "kg", type: StockTransactionType.Sale);
            });

            exception.Code.ShouldBe("Inventory:InsufficientStock");
        });
    }

    #endregion

    #region Helpers

    private async Task<IngredientDefinition> CreateTestDefinitionAsync()
    {
        var baseUnit = new UnitOfMeasure("kg", "Kilogram", UnitType.Weight);
        var definition = new IngredientDefinition(
            Guid.NewGuid(),
            $"Ingredient-{Guid.NewGuid():N}",
            $"ING-{Guid.NewGuid():N}".Substring(0, 15),
            baseUnit);
        return await _definitionRepository.InsertAsync(definition, autoSave: true);
    }

    private async Task<Ingredient> CreateTestIngredientAsync(
        decimal initialStock,
        decimal unitCost,
        decimal reorderPoint = 0,
        Guid? organizationUnitId = null)
    {
        var baseUnit = new UnitOfMeasure("kg", "Kilogram", UnitType.Weight);
        var definition = new IngredientDefinition(
            Guid.NewGuid(),
            $"Ingredient-{Guid.NewGuid():N}",
            $"ING-{Guid.NewGuid():N}".Substring(0, 15),
            baseUnit);
        await _definitionRepository.InsertAsync(definition, autoSave: true);

        var ingredient = new Ingredient(Guid.NewGuid(), definition.Id, unitCost, "TRY");
        ingredient.SetReorderPoint(reorderPoint);

        if (organizationUnitId.HasValue)
        {
            ingredient.OrganizationUnitId = organizationUnitId.Value;
        }

        if (initialStock > 0)
        {
            ingredient.AdjustStock(initialStock, "Initial stock for test");
        }

        return await _ingredientRepository.InsertAsync(ingredient, autoSave: true);
    }

    #endregion
}
