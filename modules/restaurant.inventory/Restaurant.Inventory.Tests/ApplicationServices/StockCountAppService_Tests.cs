using System;
using System.Linq;
using System.Security.Claims;
using System.Threading.Tasks;
using Restaurant.Inventory.Dtos.StockCountDtos;
using Restaurant.Inventory.Entities;
using Restaurant.Inventory.Services;
using Restaurant.Inventory.Settings;
using Restaurant.Shared.Data;
using Shouldly;
using Volo.Abp;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Identity;
using Volo.Abp.Security.Claims;
using Volo.Abp.SettingManagement;
using Volo.Abp.Timing;
using Xunit;

namespace Restaurant.Inventory.Tests.ApplicationServices;

public class StockCountAppService_Tests : InventoryIntegrationTestBase
{
    private readonly IStockCountAppService _stockCountAppService;
    private readonly IRepository<IngredientDefinition, Guid> _definitionRepository;
    private readonly IRepository<Ingredient, Guid> _ingredientRepository;
    private readonly IRepository<StockTransaction, Guid> _stockTransactionRepository;
    private readonly IRepository<OrganizationUnit, Guid> _organizationUnitRepository;
    private readonly ICurrentOrganizationUnit _currentOu;
    private readonly ISettingManager _settingManager;
    private readonly IClock _clock;
    private readonly ICurrentPrincipalAccessor _currentPrincipalAccessor;

    private static int _nextOuCode = 3000;

    public StockCountAppService_Tests()
    {
        _stockCountAppService = GetRequiredService<IStockCountAppService>();
        _definitionRepository = GetRequiredService<IRepository<IngredientDefinition, Guid>>();
        _ingredientRepository = GetRequiredService<IRepository<Ingredient, Guid>>();
        _stockTransactionRepository = GetRequiredService<IRepository<StockTransaction, Guid>>();
        _organizationUnitRepository = GetRequiredService<IRepository<OrganizationUnit, Guid>>();
        _currentOu = GetRequiredService<ICurrentOrganizationUnit>();
        _settingManager = GetRequiredService<ISettingManager>();
        _clock = GetRequiredService<IClock>();
        _currentPrincipalAccessor = GetRequiredService<ICurrentPrincipalAccessor>();

        var ou = CreateOrganizationUnitInstance("Test Branch", (_nextOuCode++).ToString());
        _organizationUnitRepository.InsertAsync(ou, autoSave: true).GetAwaiter().GetResult();
        _currentOu.Change(ou.Id);
    }

    private static readonly System.Reflection.PropertyInfo CodePropertyInfo =
        typeof(OrganizationUnit).GetProperty(nameof(OrganizationUnit.Code))!;

    private static OrganizationUnit CreateOrganizationUnitInstance(string displayName, string code)
    {
        var ou = new OrganizationUnit(Guid.NewGuid(), displayName);
        CodePropertyInfo.SetValue(ou, code);
        return ou;
    }

    #region Helpers

    private async Task<IngredientDefinition> CreateDefinitionAsync(string name, string code)
    {
        // Her tanım için TAZE bir UnitOfMeasure örneği - bkz. OrderSuggestionAppService_Tests'teki
        // aynı gerekçe (paylaşılan static UnitOfMeasure.Kilogram, aynı UoW'de birden fazla
        // IngredientDefinition'a atanınca EF owned-entity izleyicisini şaşırtıyor).
        var baseUnit = new UnitOfMeasure("kg", "Kilogram", UnitType.Weight);
        var definition = new IngredientDefinition(Guid.NewGuid(), name, code, baseUnit);
        return await _definitionRepository.InsertAsync(definition, autoSave: true);
    }

    private async Task<Ingredient> CreateIngredientAsync(IngredientDefinition definition, decimal currentStock, decimal unitCost)
    {
        var ingredient = new Ingredient(Guid.NewGuid(), definition.Id, unitCost);
        ingredient.OrganizationUnitId = _currentOu.Id!.Value;

        if (currentStock != 0)
        {
            ingredient.AdjustStock(currentStock, "seed", allowNegative: true);
        }

        return await _ingredientRepository.InsertAsync(ingredient, autoSave: true);
    }

    private async Task SeedTransactionAsync(Ingredient ingredient, decimal quantity, StockTransactionType type, int minutesAgo)
    {
        var transaction = new StockTransaction(
            Guid.NewGuid(), ingredient.Id, quantity, type, unitCost: 0, organizationUnitId: ingredient.OrganizationUnitId);

        transaction.CreationTime = _clock.Now.AddMinutes(-minutesAgo);

        await _stockTransactionRepository.InsertAsync(transaction, autoSave: true);
    }

    private static SetStockCountLineActualQuantityDto ActualQuantity(decimal? quantity, string? unitCode = null)
    {
        return new SetStockCountLineActualQuantityDto { Quantity = quantity, UnitCode = unitCode };
    }

    private IDisposable SetCurrentUser(Guid userId)
    {
        var identity = new ClaimsIdentity();
        identity.AddClaim(new Claim(AbpClaimTypes.UserId, userId.ToString()));
        return _currentPrincipalAccessor.Change(new ClaimsPrincipal(identity));
    }

    #endregion

    #region Oturum açma ve dondurma (REST-165)

    [Fact]
    public async Task Should_Create_Session_And_Freeze_Theoretical_Stock_For_Full_Count()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var definition1 = await CreateDefinitionAsync("Un", "ING-SC-FLOUR");
            var definition2 = await CreateDefinitionAsync("Şeker", "ING-SC-SUGAR");
            await CreateIngredientAsync(definition1, currentStock: 100, unitCost: 10);
            await CreateIngredientAsync(definition2, currentStock: 50, unitCost: 20);

            var stockCount = await _stockCountAppService.CreateAsync(new CreateStockCountDto { IsFullCount = true });

            stockCount.Status.ShouldBe(2); // Counting
            stockCount.SnapshotTime.ShouldNotBeNull();
            stockCount.Lines.Count.ShouldBe(2);

            foreach (var line in stockCount.Lines)
            {
                line.ActualQuantity.ShouldBeNull();
                line.IsCounted.ShouldBeFalse();
                line.DifferenceQuantity.ShouldBeNull();
            }

            var flourLine = stockCount.Lines.Single(l => l.IngredientCode == "ING-SC-FLOUR");
            flourLine.TheoreticalQuantity.ShouldBe(100m);
            flourLine.UnitCostAtSnapshot.ShouldBe(10m);
        });
    }

    [Fact]
    public async Task Should_Create_Partial_Count_With_Only_Selected_Ingredients()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var definition1 = await CreateDefinitionAsync("Tuz", "ING-SC-SALT");
            var definition2 = await CreateDefinitionAsync("Biber", "ING-SC-PEPPER");
            var definition3 = await CreateDefinitionAsync("Domates", "ING-SC-TOMATO");
            var ingredient1 = await CreateIngredientAsync(definition1, currentStock: 10, unitCost: 1);
            var ingredient2 = await CreateIngredientAsync(definition2, currentStock: 20, unitCost: 2);
            await CreateIngredientAsync(definition3, currentStock: 30, unitCost: 3);

            var stockCount = await _stockCountAppService.CreateAsync(new CreateStockCountDto
            {
                IsFullCount = false,
                IngredientIds = new() { ingredient1.Id, ingredient2.Id }
            });

            stockCount.IsFullCount.ShouldBeFalse();
            stockCount.Lines.Count.ShouldBe(2);
            stockCount.Lines.ShouldContain(l => l.IngredientCode == "ING-SC-SALT");
            stockCount.Lines.ShouldContain(l => l.IngredientCode == "ING-SC-PEPPER");
            stockCount.Lines.ShouldNotContain(l => l.IngredientCode == "ING-SC-TOMATO");
        });
    }

    [Fact]
    public async Task Should_Throw_When_Partial_Count_Has_No_Ingredient_Ids()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var exception = await Assert.ThrowsAsync<BusinessException>(async () =>
            {
                await _stockCountAppService.CreateAsync(new CreateStockCountDto { IsFullCount = false });
            });

            exception.Code.ShouldBe("Inventory:StockCountMustHaveAtLeastOneLine");
        });
    }

    [Fact]
    public async Task Should_Throw_When_Creating_Second_Open_Session_In_Same_Branch()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var definition = await CreateDefinitionAsync("Kekik", "ING-SC-THYME");
            await CreateIngredientAsync(definition, currentStock: 5, unitCost: 1);

            await _stockCountAppService.CreateAsync(new CreateStockCountDto { IsFullCount = true });

            var exception = await Assert.ThrowsAsync<BusinessException>(async () =>
            {
                await _stockCountAppService.CreateAsync(new CreateStockCountDto { IsFullCount = true });
            });

            exception.Code.ShouldBe("Inventory:StockCountSessionAlreadyOpen");
        });
    }

    #endregion

    #region Fiili miktar girişi ve fark hesaplama (REST-166)

    [Fact]
    public async Task Should_Distinguish_Not_Counted_From_Zero_Counted()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var definition1 = await CreateDefinitionAsync("Nane", "ING-SC-MINT");
            var definition2 = await CreateDefinitionAsync("Limon", "ING-SC-LEMON");
            var ingredient1 = await CreateIngredientAsync(definition1, currentStock: 10, unitCost: 5);
            await CreateIngredientAsync(definition2, currentStock: 10, unitCost: 5);

            var stockCount = await _stockCountAppService.CreateAsync(new CreateStockCountDto { IsFullCount = true });

            // Yalnızca ilk malzeme sayılıyor - fiilen SIFIR bulundu (10 birim eksik demek)
            var updated = await _stockCountAppService.SetLineActualQuantityAsync(stockCount.Id, ingredient1.Id, ActualQuantity(0));

            var countedLine = updated.Lines.Single(l => l.IngredientId == ingredient1.Id);
            countedLine.IsCounted.ShouldBeTrue();
            countedLine.ActualQuantity.ShouldBe(0m);
            countedLine.DifferenceQuantity.ShouldBe(-10m);

            var uncountedLine = updated.Lines.Single(l => l.IngredientId != ingredient1.Id);
            uncountedLine.IsCounted.ShouldBeFalse();
            uncountedLine.ActualQuantity.ShouldBeNull();
            uncountedLine.DifferenceQuantity.ShouldBeNull();
        });
    }

    [Fact]
    public async Task Should_Convert_Alternative_Unit_Input_To_Base_Unit()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var baseUnit = new UnitOfMeasure("kg", "Kilogram", UnitType.Weight);
            var definition = new IngredientDefinition(Guid.NewGuid(), "Pirinç", "ING-SC-RICE", baseUnit);
            definition.AddUnitConversion(new UnitOfMeasure("sack", "25 kg Çuval", UnitType.Weight), conversionFactor: 25, isForPurchase: true);
            await _definitionRepository.InsertAsync(definition, autoSave: true);

            var ingredient = await CreateIngredientAsync(definition, currentStock: 100, unitCost: 4);
            var stockCount = await _stockCountAppService.CreateAsync(new CreateStockCountDto { IsFullCount = true });

            // 2 çuval = 50 kg olarak saklanmalı
            var updated = await _stockCountAppService.SetLineActualQuantityAsync(
                stockCount.Id, ingredient.Id, ActualQuantity(2, "sack"));

            updated.Lines.Single().ActualQuantity.ShouldBe(50m);
        });
    }

    [Fact]
    public async Task Should_Calculate_Difference_Using_UnitCostAtSnapshot_Not_Current_Cost()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var definition = await CreateDefinitionAsync("Zeytinyağı", "ING-SC-OIL");
            var ingredient = await CreateIngredientAsync(definition, currentStock: 20, unitCost: 10);

            var stockCount = await _stockCountAppService.CreateAsync(new CreateStockCountDto { IsFullCount = true });

            // Dondurmadan SONRA maliyet değişiyor (ör. araya giren bir alış) - fark tutarı yine de
            // dondurulmuş (10) maliyetle hesaplanmalı, yeni (15) maliyetle DEĞİL (bkz. REST-166).
            var reloadedIngredient = await _ingredientRepository.GetAsync(ingredient.Id);
            reloadedIngredient.SetUnitCost(15, reloadedIngredient.Currency);
            await _ingredientRepository.UpdateAsync(reloadedIngredient, autoSave: true);

            var updated = await _stockCountAppService.SetLineActualQuantityAsync(stockCount.Id, ingredient.Id, ActualQuantity(15));

            var line = updated.Lines.Single();
            line.UnitCostAtSnapshot.ShouldBe(10m);
            line.DifferenceQuantity.ShouldBe(-5m);
            line.DifferenceAmount.ShouldBe(-50m); // -5 * 10 (dondurulmuş), -5 * 15 DEĞİL
        });
    }

    #endregion

    #region Onay ve delta hareket yazımı (REST-167)

    [Fact]
    public async Task Should_Apply_Delta_Not_Absolute_Assignment_On_Approve()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var definition = await CreateDefinitionAsync("Dana Eti", "ING-SC-BEEF");
            var ingredient = await CreateIngredientAsync(definition, currentStock: 100, unitCost: 200);

            // Dondurma anında teorik = 100
            var stockCount = await _stockCountAppService.CreateAsync(new CreateStockCountDto { IsFullCount = true });

            // Fiili sayım: 95 (gerçek kayıp 5)
            await _stockCountAppService.SetLineActualQuantityAsync(stockCount.Id, ingredient.Id, ActualQuantity(95));

            // Onaya kadar geçen sürede satışla stok 90'a düşüyor
            var inventoryManager = GetRequiredService<InventoryManager>();
            await inventoryManager.ConsumeStockAsync(ingredient.Id, 10, "kg", StockTransactionType.Sale);

            var reloadedBeforeApprove = await _ingredientRepository.GetAsync(ingredient.Id);
            reloadedBeforeApprove.CurrentStock.ShouldBe(90m);

            using (SetCurrentUser(Guid.NewGuid()))
            {
                await _stockCountAppService.ApproveAsync(stockCount.Id);
            }

            // Mutlak atama (=95) DEĞİL, delta (-5) uygulanmalı: 90 - 5 = 85
            var reloadedAfterApprove = await _ingredientRepository.GetAsync(ingredient.Id);
            reloadedAfterApprove.CurrentStock.ShouldBe(85m);
        });
    }

    [Fact]
    public async Task Should_Bypass_AllowNegativeStock_Setting_When_Approving_Negative_Difference()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            await _settingManager.SetForCurrentTenantAsync(InventorySettings.AllowNegativeStock, "false");

            var definition = await CreateDefinitionAsync("Somon", "ING-SC-SALMON");
            var ingredient = await CreateIngredientAsync(definition, currentStock: 5, unitCost: 50);

            var stockCount = await _stockCountAppService.CreateAsync(new CreateStockCountDto { IsFullCount = true });

            // Fiili sayım: 0 (fark: -5)
            await _stockCountAppService.SetLineActualQuantityAsync(stockCount.Id, ingredient.Id, ActualQuantity(0));

            // Onaya kadar 3 birim daha satılıyor -> güncel stok 2. -5 delta uygulanınca -3'e düşer.
            var inventoryManager = GetRequiredService<InventoryManager>();
            await inventoryManager.ConsumeStockAsync(ingredient.Id, 3, "kg", StockTransactionType.Sale);

            // AllowNegativeStock KAPALIYKEN bile onay başarılı olmalı (bkz. REST-167 (3))
            using (SetCurrentUser(Guid.NewGuid()))
            {
                await _stockCountAppService.ApproveAsync(stockCount.Id);
            }

            var reloaded = await _ingredientRepository.GetAsync(ingredient.Id);
            reloaded.CurrentStock.ShouldBe(-3m);
        });
    }

    [Fact]
    public async Task Should_Not_Create_Transaction_For_Uncounted_Or_Zero_Difference_Lines()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var definition1 = await CreateDefinitionAsync("Soğan", "ING-SC-ONION");
            var definition2 = await CreateDefinitionAsync("Sarımsak", "ING-SC-GARLIC");
            var uncountedIngredient = await CreateIngredientAsync(definition1, currentStock: 10, unitCost: 2);
            var exactIngredient = await CreateIngredientAsync(definition2, currentStock: 10, unitCost: 2);

            var stockCount = await _stockCountAppService.CreateAsync(new CreateStockCountDto { IsFullCount = true });

            // exactIngredient sayılıyor ama fark yok (10 = 10); uncountedIngredient hiç dokunulmuyor
            await _stockCountAppService.SetLineActualQuantityAsync(stockCount.Id, exactIngredient.Id, ActualQuantity(10));

            using (SetCurrentUser(Guid.NewGuid()))
            {
                await _stockCountAppService.ApproveAsync(stockCount.Id);
            }

            var uncountedStock = await _ingredientRepository.GetAsync(uncountedIngredient.Id);
            var exactStock = await _ingredientRepository.GetAsync(exactIngredient.Id);

            uncountedStock.CurrentStock.ShouldBe(10m);
            exactStock.CurrentStock.ShouldBe(10m);

            var transactionCount = await _stockTransactionRepository.CountAsync(
                t => t.IngredientId == uncountedIngredient.Id || t.IngredientId == exactIngredient.Id);
            transactionCount.ShouldBe(0);
        });
    }

    [Fact]
    public async Task Should_Not_Update_Ingredient_UnitCost_On_Approve()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var definition = await CreateDefinitionAsync("Tavuk", "ING-SC-CHICKEN");
            var ingredient = await CreateIngredientAsync(definition, currentStock: 20, unitCost: 30);

            var stockCount = await _stockCountAppService.CreateAsync(new CreateStockCountDto { IsFullCount = true });

            // Fazla bulundu (25 > 20 teorik) - REST-167 (4): maliyet YİNE DE güncellenmemeli
            await _stockCountAppService.SetLineActualQuantityAsync(stockCount.Id, ingredient.Id, ActualQuantity(25));
            using (SetCurrentUser(Guid.NewGuid()))
            {
                await _stockCountAppService.ApproveAsync(stockCount.Id);
            }

            var reloaded = await _ingredientRepository.GetAsync(ingredient.Id);
            reloaded.CurrentStock.ShouldBe(25m);
            reloaded.UnitCost.ShouldBe(30m); // değişmedi
        });
    }

    [Fact]
    public async Task Should_Make_Session_Read_Only_After_Approval()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var definition = await CreateDefinitionAsync("Patates", "ING-SC-POTATO");
            var ingredient = await CreateIngredientAsync(definition, currentStock: 10, unitCost: 3);

            var stockCount = await _stockCountAppService.CreateAsync(new CreateStockCountDto { IsFullCount = true });
            using (SetCurrentUser(Guid.NewGuid()))
            {
                await _stockCountAppService.ApproveAsync(stockCount.Id);
            }

            var exception = await Assert.ThrowsAsync<BusinessException>(async () =>
            {
                await _stockCountAppService.SetLineActualQuantityAsync(stockCount.Id, ingredient.Id, ActualQuantity(5));
            });

            exception.Code.ShouldBe("Inventory:StockCountNotEditableInCurrentStatus");
        });
    }

    #endregion

    #region Aktivite uyarısı ve iptal

    [Fact]
    public async Task Should_Flag_Lines_With_Activity_After_Snapshot_Without_Blocking()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var definition = await CreateDefinitionAsync("Karabiber", "ING-SC-BLACKPEPPER");
            var ingredient = await CreateIngredientAsync(definition, currentStock: 10, unitCost: 5);

            var stockCount = await _stockCountAppService.CreateAsync(new CreateStockCountDto { IsFullCount = true });

            // Dondurmadan SONRA (ör. servis sürerken) bir satış oluşuyor
            await SeedTransactionAsync(ingredient, -2, StockTransactionType.Sale, minutesAgo: 0);

            var reloaded = await _stockCountAppService.GetAsync(stockCount.Id);

            reloaded.HasAnyActivitySinceSnapshot.ShouldBeTrue();
            reloaded.Lines.Single().HasActivitySinceSnapshot.ShouldBeTrue();

            // Uyarı ENGELLEMEZ - satır girişi ve onay yine de yapılabilmeli
            var updated = await _stockCountAppService.SetLineActualQuantityAsync(stockCount.Id, ingredient.Id, ActualQuantity(8));
            updated.Lines.Single().IsCounted.ShouldBeTrue();
        });
    }

    [Fact]
    public async Task Should_Cancel_Session_And_Make_It_Read_Only()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var definition = await CreateDefinitionAsync("Fesleğen", "ING-SC-BASIL");
            var ingredient = await CreateIngredientAsync(definition, currentStock: 10, unitCost: 1);

            var stockCount = await _stockCountAppService.CreateAsync(new CreateStockCountDto { IsFullCount = true });
            var cancelled = await _stockCountAppService.CancelAsync(stockCount.Id);

            cancelled.Status.ShouldBe(4); // Cancelled

            var exception = await Assert.ThrowsAsync<BusinessException>(async () =>
            {
                await _stockCountAppService.SetLineActualQuantityAsync(stockCount.Id, ingredient.Id, ActualQuantity(5));
            });

            exception.Code.ShouldBe("Inventory:StockCountNotEditableInCurrentStatus");
        });
    }

    #endregion
}
