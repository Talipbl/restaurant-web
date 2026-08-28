using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Claims;
using System.Threading.Tasks;
using Restaurant.Inventory.Dtos.StockCountDtos;
using Restaurant.Inventory.Entities;
using Restaurant.Inventory.Services;
using Restaurant.Inventory.Settings;
using Restaurant.Inventory.Tests.Fakes;
using Restaurant.Order.Features;
using Restaurant.Shared.Data;
using Restaurant.Shared.Organizations;
using Shouldly;
using Volo.Abp;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Features;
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
    private readonly FakeOpenOrderCountProvider _fakeOpenOrderCountProvider;
    private readonly BranchOperationStateManager _branchOperationStateManager;
    private readonly FakeStockVisibilityGuard _stockVisibilityGuard;
    private readonly FakeFeatureChecker _featureChecker;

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
        _fakeOpenOrderCountProvider = (FakeOpenOrderCountProvider)GetRequiredService<IOpenOrderCountProvider>();
        _branchOperationStateManager = GetRequiredService<BranchOperationStateManager>();
        _stockVisibilityGuard = (FakeStockVisibilityGuard)GetRequiredService<IStockVisibilityGuard>();
        _featureChecker = (FakeFeatureChecker)GetRequiredService<IFeatureChecker>();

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

    /// <summary>
    /// bkz. REST-208 - CreateAsync artık yalnızca Taslak üretir; testlerin çoğu Counting'e ihtiyaç
    /// duyduğundan (SetLineActualQuantityAsync/ApproveAsync yalnızca Counting'de çalışır) bu helper
    /// Create+Start'ı art arda çağırır. StartAsync tam sayımda BranchOperationStateManager.
    /// FreezeAsync'i CurrentUser.GetId() ile çağırdığından (bkz. StockCountAppService.StartAsync),
    /// bir current user set edilmesi gerekir - testin kendi SetCurrentUser'ı ile çakışmaması için
    /// rastgele bir kullanıcı kullanılır (FrozenByUserId hiçbir testte assert edilmiyor).
    /// </summary>
    private async Task<StockCountDto> CreateAndStartAsync(CreateStockCountDto input)
    {
        var created = await _stockCountAppService.CreateAsync(input);

        using (SetCurrentUser(Guid.NewGuid()))
        {
            return await _stockCountAppService.StartAsync(created.Id);
        }
    }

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

    #region Taslak/Sayımda ayrımı ve şube dondurma (REST-208)

    [Fact]
    public async Task Should_Create_Draft_Without_Lines_Or_Snapshot()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var definition = await CreateDefinitionAsync("Un", "ING-SC-FLOUR-DRAFT");
            await CreateIngredientAsync(definition, currentStock: 100, unitCost: 10);

            var stockCount = await _stockCountAppService.CreateAsync(new CreateStockCountDto { IsFullCount = true });

            stockCount.Status.ShouldBe(1); // Draft
            stockCount.SnapshotTime.ShouldBeNull();
            stockCount.Lines.ShouldBeEmpty();
        });
    }

    [Fact]
    public async Task Should_Start_Session_And_Freeze_Theoretical_Stock_For_Full_Count()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var definition1 = await CreateDefinitionAsync("Un", "ING-SC-FLOUR");
            var definition2 = await CreateDefinitionAsync("Şeker", "ING-SC-SUGAR");
            await CreateIngredientAsync(definition1, currentStock: 100, unitCost: 10);
            await CreateIngredientAsync(definition2, currentStock: 50, unitCost: 20);

            var stockCount = await CreateAndStartAsync(new CreateStockCountDto { IsFullCount = true });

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

            (await _branchOperationStateManager.IsStockFrozenAsync(_currentOu.Id!.Value)).ShouldBeTrue();
        });
    }

    [Fact]
    public async Task Should_Not_Freeze_Branch_For_Partial_Count()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var definition = await CreateDefinitionAsync("Tuz", "ING-SC-SALT-NOFREEZE");
            var ingredient = await CreateIngredientAsync(definition, currentStock: 10, unitCost: 1);

            await CreateAndStartAsync(new CreateStockCountDto
            {
                IsFullCount = false,
                IngredientIds = new() { ingredient.Id }
            });

            (await _branchOperationStateManager.IsStockFrozenAsync(_currentOu.Id!.Value)).ShouldBeFalse();
        });
    }

    [Fact]
    public async Task Should_Throw_When_Starting_With_Open_Orders_In_Branch()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var definition = await CreateDefinitionAsync("Zencefil", "ING-SC-GINGER");
            await CreateIngredientAsync(definition, currentStock: 10, unitCost: 1);

            _fakeOpenOrderCountProvider.SetOpenOrderCount(_currentOu.Id!.Value, 3);

            var created = await _stockCountAppService.CreateAsync(new CreateStockCountDto { IsFullCount = true });

            var exception = await Assert.ThrowsAsync<BusinessException>(async () =>
            {
                await _stockCountAppService.StartAsync(created.Id);
            });

            exception.Code.ShouldBe("Inventory:StockCountBranchHasOpenOrders");
            exception.Data["OpenOrderCount"].ShouldBe(3);

            // Şube dondurulmamış olmalı - dondurma yalnızca başarılı Start'ta gerçekleşir
            (await _branchOperationStateManager.IsStockFrozenAsync(_currentOu.Id!.Value)).ShouldBeFalse();
        });
    }

    /// <summary>bkz. REST-259/REST-260 - Order feature kapalıysa "açık adisyon" kavramı yok;
    /// yukarıdaki Should_Throw testiyle AYNI kurulum, tek fark feature'ın kapalı olması.</summary>
    [Fact]
    public async Task Should_Not_Throw_When_Order_Feature_Disabled_Even_With_Open_Orders()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var definition = await CreateDefinitionAsync("Karabiber", "ING-SC-PEPPER-NOFEATURE");
            await CreateIngredientAsync(definition, currentStock: 10, unitCost: 1);

            _fakeOpenOrderCountProvider.SetOpenOrderCount(_currentOu.Id!.Value, 3);

            var created = await _stockCountAppService.CreateAsync(new CreateStockCountDto { IsFullCount = true });

            _featureChecker.SetEnabled(OrderFeatures.GroupName, false);
            try
            {
                using (SetCurrentUser(Guid.NewGuid()))
                {
                    await Should.NotThrowAsync(() => _stockCountAppService.StartAsync(created.Id));
                }
            }
            finally
            {
                _featureChecker.SetEnabled(OrderFeatures.GroupName, true);
            }
        });
    }

    [Fact]
    public async Task Should_Unfreeze_Branch_On_Approve_For_Full_Count()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var definition = await CreateDefinitionAsync("Kimyon", "ING-SC-CUMIN");
            await CreateIngredientAsync(definition, currentStock: 10, unitCost: 1);

            var stockCount = await CreateAndStartAsync(new CreateStockCountDto { IsFullCount = true });
            (await _branchOperationStateManager.IsStockFrozenAsync(_currentOu.Id!.Value)).ShouldBeTrue();

            using (SetCurrentUser(Guid.NewGuid()))
            {
                await _stockCountAppService.ApproveAsync(stockCount.Id);
            }

            (await _branchOperationStateManager.IsStockFrozenAsync(_currentOu.Id!.Value)).ShouldBeFalse();
        });
    }

    [Fact]
    public async Task Should_Unfreeze_Branch_On_Cancel_After_Start_For_Full_Count()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var definition = await CreateDefinitionAsync("Karanfil", "ING-SC-CLOVE");
            await CreateIngredientAsync(definition, currentStock: 10, unitCost: 1);

            var stockCount = await CreateAndStartAsync(new CreateStockCountDto { IsFullCount = true });
            (await _branchOperationStateManager.IsStockFrozenAsync(_currentOu.Id!.Value)).ShouldBeTrue();

            await _stockCountAppService.CancelAsync(stockCount.Id);

            (await _branchOperationStateManager.IsStockFrozenAsync(_currentOu.Id!.Value)).ShouldBeFalse();
        });
    }

    /// <summary>
    /// bkz. REST-208 (2) - kritik regresyon: Taslak'tan (hiç Start edilmemiş) iptal edilen tam sayım
    /// hiçbir zaman dondurulmamıştır. CancelAsync körlemesine Unfreeze çağırırsa
    /// BranchOperationState satırı olmadığından EntityNotFoundException fırlardı.
    /// </summary>
    [Fact]
    public async Task Should_Cancel_Draft_Full_Count_Without_Throwing_When_Branch_Was_Never_Frozen()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var definition = await CreateDefinitionAsync("Nane Kurusu", "ING-SC-DRIEDMINT");
            await CreateIngredientAsync(definition, currentStock: 10, unitCost: 1);

            var stockCount = await _stockCountAppService.CreateAsync(new CreateStockCountDto { IsFullCount = true });

            var exception = await Record.ExceptionAsync(async () =>
            {
                await _stockCountAppService.CancelAsync(stockCount.Id);
            });

            exception.ShouldBeNull();
            (await _branchOperationStateManager.IsStockFrozenAsync(_currentOu.Id!.Value)).ShouldBeFalse();
        });
    }

    #endregion

    #region Yolda transfer / bekleyen mal kabul uyarısı (REST-209)

    [Fact]
    public async Task StartAsync_Should_Report_Incoming_In_Transit_Transfer_Count()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var definition = await CreateDefinitionAsync("Fesleğen", "ING-SC-INTRANSIT");
            await CreateIngredientAsync(definition, currentStock: 10, unitCost: 1);

            var otherOu = CreateOrganizationUnitInstance("Diğer Şube", (_nextOuCode++).ToString());
            await _organizationUnitRepository.InsertAsync(otherOu, autoSave: true);

            var transferRepository = GetRequiredService<IRepository<StockTransfer, Guid>>();
            var transfer = new StockTransfer(Guid.NewGuid(), otherOu.Id, _currentOu.Id!.Value, "TR-INTRANSIT-001");
            transfer.AddLines(new[] { (definition.Id, 5m, "kg") });
            transfer.Send(Guid.NewGuid(), _clock.Now, new Dictionary<Guid, decimal> { [definition.Id] = 1m });
            await transferRepository.InsertAsync(transfer, autoSave: true);

            var stockCount = await CreateAndStartAsync(new CreateStockCountDto { IsFullCount = true });

            stockCount.InTransitTransferCount.ShouldBe(1);
        });
    }

    [Fact]
    public async Task StartAsync_Should_Report_Pending_GoodsReceipt_Count()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var definition = await CreateDefinitionAsync("Kişniş", "ING-SC-PENDINGPO");
            await CreateIngredientAsync(definition, currentStock: 10, unitCost: 1);

            var purchaseOrderRepository = GetRequiredService<IRepository<PurchaseOrder, Guid>>();
            var purchaseOrder = new PurchaseOrder(
                Guid.NewGuid(), _currentOu.Id!.Value, Guid.NewGuid(), "PO-PENDING-001", _clock.Now, "TRY");
            purchaseOrder.AddLine(definition.Id, 10, "kg", 5, 0);
            purchaseOrder.SubmitForApproval();
            purchaseOrder.Approve(Guid.NewGuid(), _clock.Now);
            purchaseOrder.MarkAsSent();
            await purchaseOrderRepository.InsertAsync(purchaseOrder, autoSave: true);

            var stockCount = await CreateAndStartAsync(new CreateStockCountDto { IsFullCount = true });

            stockCount.PendingGoodsReceiptCount.ShouldBe(1);
        });
    }

    [Fact]
    public async Task GetAsync_Should_Not_Report_InTransitTransferCount_Or_PendingGoodsReceiptCount()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var definition = await CreateDefinitionAsync("Zerdeçal", "ING-SC-NOWARN");
            await CreateIngredientAsync(definition, currentStock: 10, unitCost: 1);

            var stockCount = await CreateAndStartAsync(new CreateStockCountDto { IsFullCount = true });

            // bkz. tasarım kararı 5 - bu iki alan yalnızca StartAsync yanıtında dolu, GetAsync'te 0.
            var reloaded = await _stockCountAppService.GetAsync(stockCount.Id);

            reloaded.InTransitTransferCount.ShouldBe(0);
            reloaded.PendingGoodsReceiptCount.ShouldBe(0);
        });
    }

    #endregion

    #region Oturum açma (REST-165)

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

            var stockCount = await CreateAndStartAsync(new CreateStockCountDto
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

            var stockCount = await CreateAndStartAsync(new CreateStockCountDto { IsFullCount = true });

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
            var stockCount = await CreateAndStartAsync(new CreateStockCountDto { IsFullCount = true });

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

            var stockCount = await CreateAndStartAsync(new CreateStockCountDto { IsFullCount = true });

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

            // bkz. REST-209 - kısmi sayım kasıtlı: tam sayım donmuş olurdu ve aşağıdaki "onaya kadar
            // satışla stok düşüyor" adımı guard tarafından reddedilirdi (donmuş şubede hiçbir stok
            // hareketi yazılamaz). Bu test Approve'un delta mantığını doğruluyor, dondurmayı DEĞİL -
            // o senaryo StockCountAppService_Tests'teki REST-209 bölümünde ayrıca test ediliyor.
            var stockCount = await CreateAndStartAsync(new CreateStockCountDto
            {
                IsFullCount = false,
                IngredientIds = new() { ingredient.Id }
            });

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

            // bkz. REST-209 - kısmi sayım kasıtlı, bkz. Should_Apply_Delta_Not_Absolute_Assignment_On_Approve'daki gerekçe.
            var stockCount = await CreateAndStartAsync(new CreateStockCountDto
            {
                IsFullCount = false,
                IngredientIds = new() { ingredient.Id }
            });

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

            var stockCount = await CreateAndStartAsync(new CreateStockCountDto { IsFullCount = true });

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

            var stockCount = await CreateAndStartAsync(new CreateStockCountDto { IsFullCount = true });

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

            var stockCount = await CreateAndStartAsync(new CreateStockCountDto { IsFullCount = true });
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

    #region REST-212 - Satır Bazlı Teorik Stok Dondurma (Kısmi Sayımda Çift Sayım)

    /// <summary>
    /// Ticket'ın somut senaryosu birebir: teorik 100, T0→Tc arası satış 10 (fiziksel raf 90),
    /// sayımcı 90 yazar, Tc→onay arası satış 5 daha (sistem 85). Eski davranış (teorik hep T0=100)
    /// delta=90-100=-10 uygulayıp 85-10=75 üretirdi (10 birim hayalet kayıp). Düzeltmeyle teorik
    /// Tc anında (90) yeniden damgalandığından delta=0, sonuç zaten doğru olan 85'te kalır.
    /// </summary>
    [Fact]
    public async Task Should_Not_Double_Count_Movement_Between_Session_Start_And_Actual_Count_In_Partial_Count()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var definition = await CreateDefinitionAsync("Kayısı", "ING-SC-APRICOT");
            var ingredient = await CreateIngredientAsync(definition, currentStock: 100, unitCost: 1);

            var stockCount = await CreateAndStartAsync(new CreateStockCountDto
            {
                IsFullCount = false,
                IngredientIds = new() { ingredient.Id }
            });

            var inventoryManager = GetRequiredService<InventoryManager>();

            // T0 -> Tc arası: 10 birim satılıyor (fiziksel raf artık 90, sistem de 90).
            await inventoryManager.ConsumeStockAsync(ingredient.Id, 10, "kg", StockTransactionType.Sale);

            // Tc: sayımcı fiziksel rafı sayıyor -> 90 (doğru fiziksel sayım).
            var updated = await _stockCountAppService.SetLineActualQuantityAsync(stockCount.Id, ingredient.Id, ActualQuantity(90));

            var line = updated.Lines.Single();
            line.TheoreticalQuantity.ShouldBe(90m); // T0 (100) DEĞİL, Tc anındaki güncel stok
            line.DifferenceQuantity.ShouldBe(0m);
            line.CountedAt.ShouldNotBeNull();

            // Tc -> onay arası: 5 birim daha satılıyor (sistem 85).
            await inventoryManager.ConsumeStockAsync(ingredient.Id, 5, "kg", StockTransactionType.Sale);

            using (SetCurrentUser(Guid.NewGuid()))
            {
                await _stockCountAppService.ApproveAsync(stockCount.Id);
            }

            var reloaded = await _ingredientRepository.GetAsync(ingredient.Id);
            reloaded.CurrentStock.ShouldBe(85m); // 75 DEĞİL - hayalet kayıp yok
        });
    }

    /// <summary>Bir satır düzeltilirse (SetActualQuantity tekrar çağrılırsa), teorik değer İKİNCİ çağrının anındaki güncel stoğa yeniden damgalanır.</summary>
    [Fact]
    public async Task Should_Restamp_TheoreticalQuantity_On_Correction()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var definition = await CreateDefinitionAsync("Kiraz", "ING-SC-CHERRY");
            var ingredient = await CreateIngredientAsync(definition, currentStock: 50, unitCost: 1);

            var stockCount = await CreateAndStartAsync(new CreateStockCountDto
            {
                IsFullCount = false,
                IngredientIds = new() { ingredient.Id }
            });

            var first = await _stockCountAppService.SetLineActualQuantityAsync(stockCount.Id, ingredient.Id, ActualQuantity(48));
            first.Lines.Single().TheoreticalQuantity.ShouldBe(50m);
            var firstCountedAt = first.Lines.Single().CountedAt;
            firstCountedAt.ShouldNotBeNull();

            var inventoryManager = GetRequiredService<InventoryManager>();
            await inventoryManager.ConsumeStockAsync(ingredient.Id, 3, "kg", StockTransactionType.Sale); // sistem artık 47

            // Sayımcı düzeltiyor: 45 (ikinci çağrı GÜNCEL 47'yi görmeli, eski 50'yi DEĞİL).
            var corrected = await _stockCountAppService.SetLineActualQuantityAsync(stockCount.Id, ingredient.Id, ActualQuantity(45));

            var correctedLine = corrected.Lines.Single();
            correctedLine.TheoreticalQuantity.ShouldBe(47m);
            correctedLine.DifferenceQuantity.ShouldBe(-2m);
            correctedLine.CountedAt.ShouldNotBeNull();
            correctedLine.CountedAt.ShouldNotBe(firstCountedAt);
        });
    }

    /// <summary>Sayılmamış (ActualQuantity=null) bir satır damgalanmaz - TheoreticalQuantity T0'da kalır ve Approve'a hiç girmez (mevcut kural, REST-212 ile bozulmamalı).</summary>
    [Fact]
    public async Task Should_Not_Stamp_Uncounted_Line_And_Should_Not_Affect_Approve()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var countedDefinition = await CreateDefinitionAsync("Elma", "ING-SC-APPLE");
            var uncountedDefinition = await CreateDefinitionAsync("Armut", "ING-SC-PEAR");
            var countedIngredient = await CreateIngredientAsync(countedDefinition, currentStock: 20, unitCost: 1);
            var uncountedIngredient = await CreateIngredientAsync(uncountedDefinition, currentStock: 30, unitCost: 1);

            var stockCount = await CreateAndStartAsync(new CreateStockCountDto
            {
                IsFullCount = false,
                IngredientIds = new() { countedIngredient.Id, uncountedIngredient.Id }
            });

            await _stockCountAppService.SetLineActualQuantityAsync(stockCount.Id, countedIngredient.Id, ActualQuantity(20));

            var inventoryManager = GetRequiredService<InventoryManager>();
            await inventoryManager.ConsumeStockAsync(uncountedIngredient.Id, 5, "kg", StockTransactionType.Sale); // sayılmayan malzemede hareket

            using (SetCurrentUser(Guid.NewGuid()))
            {
                await _stockCountAppService.ApproveAsync(stockCount.Id);
            }

            var uncountedStock = await _ingredientRepository.GetAsync(uncountedIngredient.Id);
            uncountedStock.CurrentStock.ShouldBe(25m); // yalnızca gerçek satış etkiledi, sayım hiç dokunmadı

            var reloaded = await _stockCountAppService.GetAsync(stockCount.Id);
            var uncountedLine = reloaded.Lines.Single(l => l.IngredientId == uncountedIngredient.Id);
            uncountedLine.IsCounted.ShouldBeFalse();
            uncountedLine.CountedAt.ShouldBeNull();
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

            var stockCount = await CreateAndStartAsync(new CreateStockCountDto { IsFullCount = true });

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

    /// <summary>
    /// bkz. REST-212 - bir satır SAYILDIKTAN SONRA (kendi CountedAt'inden sonra) oluşan bir hareket
    /// hâlâ uyarı göstermeli - bu, sayım sonucunun artık yansıtmadığı GERÇEK bir sonradan-değişim.
    /// </summary>
    [Fact]
    public async Task Should_Flag_Counted_Line_When_Activity_Happens_After_Its_Own_CountedAt()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var definition = await CreateDefinitionAsync("Tarçın", "ING-SC-CINNAMON");
            var ingredient = await CreateIngredientAsync(definition, currentStock: 10, unitCost: 1);

            var stockCount = await CreateAndStartAsync(new CreateStockCountDto
            {
                IsFullCount = false,
                IngredientIds = new() { ingredient.Id }
            });

            await _stockCountAppService.SetLineActualQuantityAsync(stockCount.Id, ingredient.Id, ActualQuantity(10));

            // Sayımdan SONRA bir hareket oluşuyor.
            await SeedTransactionAsync(ingredient, -1, StockTransactionType.Sale, minutesAgo: 0);

            var reloaded = await _stockCountAppService.GetAsync(stockCount.Id);

            reloaded.Lines.Single().HasActivitySinceSnapshot.ShouldBeTrue();
        });
    }

    /// <summary>
    /// bkz. REST-212 - T0→Tc arasında (sayımdan ÖNCE) oluşan ve REST-212'nin restamp'iyle zaten
    /// doğru şekilde absorbe edilen bir hareket, sayılmış bir satırda ARTIK yanlış alarm üretmemeli
    /// (referans artık kendi CountedAt'i, oturumun T0'ı DEĞİL).
    /// </summary>
    [Fact]
    public async Task Should_Not_Flag_Counted_Line_For_Activity_That_Happened_Before_Its_Own_CountedAt()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var definition = await CreateDefinitionAsync("Muskat", "ING-SC-NUTMEG");
            var ingredient = await CreateIngredientAsync(definition, currentStock: 10, unitCost: 1);

            var stockCount = await CreateAndStartAsync(new CreateStockCountDto
            {
                IsFullCount = false,
                IngredientIds = new() { ingredient.Id }
            });

            var inventoryManager = GetRequiredService<InventoryManager>();
            // T0 -> Tc arası (sayımdan ÖNCE) bir hareket - REST-212 restamp'iyle zaten absorbe edilir.
            await inventoryManager.ConsumeStockAsync(ingredient.Id, 2, "kg", StockTransactionType.Sale);

            var updated = await _stockCountAppService.SetLineActualQuantityAsync(stockCount.Id, ingredient.Id, ActualQuantity(8));

            updated.Lines.Single().HasActivitySinceSnapshot.ShouldBeFalse();
        });
    }

    [Fact]
    public async Task Should_Cancel_Session_And_Make_It_Read_Only()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var definition = await CreateDefinitionAsync("Fesleğen", "ING-SC-BASIL");
            var ingredient = await CreateIngredientAsync(definition, currentStock: 10, unitCost: 1);

            var stockCount = await CreateAndStartAsync(new CreateStockCountDto { IsFullCount = true });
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

    #region REST-211 - Stok Görünürlük Kısıtı

    /// <summary>
    /// bkz. REST-211 kritik bulgu: TheoreticalQuantity gizlense bile Difference alanları açık
    /// kalırsa sayan kişi kendi girdiği ActualQuantity'den Theoretical = Actual - Difference ile
    /// geri hesaplayabilir - bu yüzden üçü birden (Theoretical/DifferenceQuantity/DifferenceAmount)
    /// ve toplam (TotalDifferenceAmount) maskelenmeli.
    /// </summary>
    [Fact]
    public async Task Should_Mask_TheoreticalQuantity_And_Difference_Fields_When_Branch_Is_Hidden()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var definition = await CreateDefinitionAsync("Gizli Un", "ING-SC-HIDDEN-FLOUR");
            var ingredient = await CreateIngredientAsync(definition, currentStock: 100, unitCost: 10);

            var stockCount = await CreateAndStartAsync(new CreateStockCountDto { IsFullCount = true });
            await _stockCountAppService.SetLineActualQuantityAsync(stockCount.Id, ingredient.Id, ActualQuantity(95));

            _stockVisibilityGuard.SetHidden(_currentOu.Id!.Value, true);
            try
            {
                var reloaded = await _stockCountAppService.GetAsync(stockCount.Id);

                var line = reloaded.Lines.Single();
                line.TheoreticalQuantity.ShouldBeNull();
                line.DifferenceQuantity.ShouldBeNull();
                line.DifferenceAmount.ShouldBeNull();
                line.ActualQuantity.ShouldBe(95m); // sayanın kendi girdiği değer gizlenmez
                reloaded.TotalDifferenceAmount.ShouldBeNull();
            }
            finally
            {
                _stockVisibilityGuard.SetHidden(_currentOu.Id!.Value, false);
            }
        });
    }

    [Fact]
    public async Task Should_Not_Mask_TheoreticalQuantity_When_Branch_Is_Not_Hidden()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var definition = await CreateDefinitionAsync("Görünür Un", "ING-SC-VISIBLE-FLOUR");
            var ingredient = await CreateIngredientAsync(definition, currentStock: 100, unitCost: 10);

            var stockCount = await CreateAndStartAsync(new CreateStockCountDto { IsFullCount = true });
            var updated = await _stockCountAppService.SetLineActualQuantityAsync(stockCount.Id, ingredient.Id, ActualQuantity(95));

            var line = updated.Lines.Single();
            line.TheoreticalQuantity.ShouldBe(100m);
            line.DifferenceQuantity.ShouldBe(-5m);
            updated.TotalDifferenceAmount.ShouldNotBeNull();
        });
    }

    #endregion
}
