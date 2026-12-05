using System;
using System.Linq;
using System.Threading.Tasks;
using Restaurant.Inventory.Dtos.OrderSuggestionDtos;
using Restaurant.Inventory.Dtos.PurchaseOrderDtos;
using Restaurant.Inventory.Dtos.SupplierDtos;
using Restaurant.Inventory.Dtos.SupplierIngredientDtos;
using Restaurant.Inventory.Entities;
using Restaurant.Inventory.Services;
using Restaurant.Inventory.Tests.Fakes;
using Restaurant.Shared.Data;
using Shouldly;
using Volo.Abp;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Identity;
using Volo.Abp.Timing;
using Xunit;

namespace Restaurant.Inventory.Tests.ApplicationServices;

public class OrderSuggestionAppService_Tests : InventoryIntegrationTestBase
{
    private readonly IOrderSuggestionAppService _orderSuggestionAppService;
    private readonly ISupplierAppService _supplierAppService;
    private readonly ISupplierIngredientAppService _supplierIngredientAppService;
    private readonly IPurchaseOrderAppService _purchaseOrderAppService;
    private readonly IRepository<IngredientDefinition, Guid> _definitionRepository;
    private readonly IRepository<Ingredient, Guid> _ingredientRepository;
    private readonly IRepository<StockTransaction, Guid> _stockTransactionRepository;
    private readonly IRepository<OrganizationUnit, Guid> _organizationUnitRepository;
    private readonly ICurrentOrganizationUnit _currentOu;
    private readonly IClock _clock;
    private readonly FakeStockVisibilityGuard _stockVisibilityGuard;

    private static int _identitySequence;
    private static int _nextOuCode = 2000;

    public OrderSuggestionAppService_Tests()
    {
        _orderSuggestionAppService = GetRequiredService<IOrderSuggestionAppService>();
        _supplierAppService = GetRequiredService<ISupplierAppService>();
        _supplierIngredientAppService = GetRequiredService<ISupplierIngredientAppService>();
        _purchaseOrderAppService = GetRequiredService<IPurchaseOrderAppService>();
        _definitionRepository = GetRequiredService<IRepository<IngredientDefinition, Guid>>();
        _ingredientRepository = GetRequiredService<IRepository<Ingredient, Guid>>();
        _stockTransactionRepository = GetRequiredService<IRepository<StockTransaction, Guid>>();
        _organizationUnitRepository = GetRequiredService<IRepository<OrganizationUnit, Guid>>();
        _currentOu = GetRequiredService<ICurrentOrganizationUnit>();
        _clock = GetRequiredService<IClock>();
        _stockVisibilityGuard = (FakeStockVisibilityGuard)GetRequiredService<IStockVisibilityGuard>();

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

    private async Task<Guid> CreateSupplierAsync(string title, string code)
    {
        var dto = await _supplierAppService.CreateAsync(new CreateSupplierDto
        {
            Title = title,
            Code = code,
            IdentityNumber = NextIdentityNumber()
        });

        return dto.Id;
    }

    private async Task<IngredientDefinition> CreateDefinitionAsync(string name, string code)
    {
        // UnitOfMeasure.Kilogram paylaşılan static bir örnek - aynı unit of work içinde birden
        // fazla IngredientDefinition'a AYNI CLR nesnesini BaseUnit olarak atamak, owned entity
        // değişiklik izleyicisini şaşırtıyor (bkz. bu dosyadaki çoklu-tanım testi). Bu yüzden her
        // tanım için TAZE bir UnitOfMeasure örneği oluşturuluyor.
        var baseUnit = new UnitOfMeasure("kg", "Kilogram", UnitType.Weight);
        var definition = new IngredientDefinition(Guid.NewGuid(), name, code, baseUnit);
        return await _definitionRepository.InsertAsync(definition, autoSave: true);
    }

    private async Task<Ingredient> CreateIngredientAsync(
        IngredientDefinition definition,
        decimal currentStock,
        decimal reorderPoint,
        decimal? targetStockLevel = null,
        int? leadTimeDays = null,
        Guid? preferredSupplierId = null)
    {
        var ingredient = new Ingredient(Guid.NewGuid(), definition.Id, unitCost: 10m);
        ingredient.OrganizationUnitId = _currentOu.Id!.Value;
        ingredient.AdjustStock(currentStock, "seed");
        ingredient.SetReorderPoint(reorderPoint);
        ingredient.SetTargetStockLevel(targetStockLevel);
        ingredient.SetLeadTime(leadTimeDays);
        ingredient.SetPreferredSupplier(preferredSupplierId);

        return await _ingredientRepository.InsertAsync(ingredient, autoSave: true);
    }

    private async Task SeedConsumptionAsync(Ingredient ingredient, decimal totalConsumed, int daysAgo = 5)
    {
        var transaction = new StockTransaction(
            Guid.NewGuid(), ingredient.Id, -totalConsumed, StockTransactionType.Sale,
            unitCost: 0, organizationUnitId: ingredient.OrganizationUnitId);

        transaction.CreationTime = _clock.Now.Date.AddDays(-daysAgo);

        await _stockTransactionRepository.InsertAsync(transaction, autoSave: true);
    }

    private async Task<Guid> CreatePriceAsync(
        Guid supplierId, Guid definitionId, decimal unitPrice, string purchaseUnitCode = "kg",
        decimal? minimumOrderQuantity = null)
    {
        var dto = await _supplierIngredientAppService.CreateAsync(new CreateSupplierIngredientDto
        {
            SupplierId = supplierId,
            IngredientDefinitionId = definitionId,
            UnitPrice = unitPrice,
            TaxRate = 0,
            Currency = "TRY",
            PurchaseUnitCode = purchaseUnitCode,
            ValidFrom = new DateTime(2026, 1, 1),
            MinimumOrderQuantity = minimumOrderQuantity
        });

        return dto.Id;
    }

    private static string NextIdentityNumber()
    {
        var sequence = System.Threading.Interlocked.Increment(ref _identitySequence);
        return (50000000000L + sequence).ToString();
    }

    #endregion

    #region Öneri hesabı (REST-162)

    [Fact]
    public async Task Should_Suggest_Order_Using_Consumption_Formula_When_TargetStockLevel_Not_Set()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var supplierId = await CreateSupplierAsync("Consumption Supplier", "SUP-OS-CONS");
            var definition = await CreateDefinitionAsync("Un", "ING-OS-FLOUR");
            await CreatePriceAsync(supplierId, definition.Id, unitPrice: 10);

            // ReorderPoint=50, CurrentStock=30, LeadTimeDays=5; günlük tüketim 300/30=10
            var ingredient = await CreateIngredientAsync(definition, currentStock: 30, reorderPoint: 50, leadTimeDays: 5);
            await SeedConsumptionAsync(ingredient, totalConsumed: 300);

            var suggestions = await _orderSuggestionAppService.GetListAsync();
            var suggestion = suggestions.Single(s => s.IngredientDefinitionId == definition.Id);

            suggestion.DailyConsumptionRate.ShouldBe(10m);
            suggestion.LeadTimeDays.ShouldBe(5);
            suggestion.UsedDefaultLeadTime.ShouldBeFalse();
            // 10 * (5 + 3 varsayılan emniyet günü) + 50 - 30 = 80 + 20 = 100
            suggestion.SuggestedBaseQuantity.ShouldBe(100m);
            suggestion.SuggestedPurchaseQuantity.ShouldBe(100m);
            suggestion.SupplierId.ShouldBe(supplierId);
        });
    }

    [Fact]
    public async Task Should_Not_Include_Ingredient_When_Suggestion_Is_Not_Positive()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var definition = await CreateDefinitionAsync("Tuz", "ING-OS-SALT");
            await CreateIngredientAsync(definition, currentStock: 1000, reorderPoint: 10);
            // Hiç tüketim yok -> dailyRate=0 -> 0*(..)+10-1000 < 0 -> öneri üretilmez

            var suggestions = await _orderSuggestionAppService.GetListAsync();

            suggestions.ShouldNotContain(s => s.IngredientDefinitionId == definition.Id);
        });
    }

    [Fact]
    public async Task Should_Use_TargetStockLevel_Consistent_With_Entity_Method_When_Defined()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var supplierId = await CreateSupplierAsync("Target Supplier", "SUP-OS-TARGET");
            var definition = await CreateDefinitionAsync("Şeker", "ING-OS-SUGAR");
            await CreatePriceAsync(supplierId, definition.Id, unitPrice: 10);

            // Hedef stok tanımlıysa öneri yalnız "hedef − mevcut" olur; tüketime dayalı formül
            // (günlük tüketim × (tedarik + emniyet günü) + yeniden sipariş noktası − mevcut) tüketim
            // sıfır olsa da kullanılmaz.
            var ingredient = await CreateIngredientAsync(
                definition, currentStock: 20, reorderPoint: 10, targetStockLevel: 100, leadTimeDays: 5);

            var suggestions = await _orderSuggestionAppService.GetListAsync();
            var suggestion = suggestions.Single(s => s.IngredientDefinitionId == definition.Id);

            suggestion.SuggestedBaseQuantity.ShouldBe(80m); // 100 - 20
            suggestion.SuggestedBaseQuantity.ShouldBe(ingredient.CalculateSuggestedOrderQuantity());
        });
    }

    [Fact]
    public async Task Should_Use_Default_LeadTime_And_Flag_It_When_Ingredient_LeadTimeDays_Is_Null()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var supplierId = await CreateSupplierAsync("DefaultLeadTime Supplier", "SUP-OS-DEFLEAD");
            var definition = await CreateDefinitionAsync("Biber", "ING-OS-PEPPER");
            await CreatePriceAsync(supplierId, definition.Id, unitPrice: 10);

            var ingredient = await CreateIngredientAsync(definition, currentStock: 30, reorderPoint: 50, leadTimeDays: null);
            await SeedConsumptionAsync(ingredient, totalConsumed: 300);

            var suggestions = await _orderSuggestionAppService.GetListAsync();
            var suggestion = suggestions.Single(s => s.IngredientDefinitionId == definition.Id);

            suggestion.UsedDefaultLeadTime.ShouldBeTrue();
            suggestion.LeadTimeDays.ShouldBe(7); // InventorySettings.DefaultLeadTimeDays varsayılanı
        });
    }

    #endregion

    #region Tedarikçi seçimi (REST-145)

    [Fact]
    public async Task Should_Select_Preferred_Supplier_Even_When_Not_Cheapest()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var cheapSupplierId = await CreateSupplierAsync("Cheap Supplier", "SUP-OS-CHEAP1");
            var preferredSupplierId = await CreateSupplierAsync("Preferred Supplier", "SUP-OS-PREF1");
            var definition = await CreateDefinitionAsync("Domates", "ING-OS-TOMATO1");
            await CreatePriceAsync(cheapSupplierId, definition.Id, unitPrice: 8);
            await CreatePriceAsync(preferredSupplierId, definition.Id, unitPrice: 10);

            var ingredient = await CreateIngredientAsync(
                definition, currentStock: 30, reorderPoint: 50, leadTimeDays: 5, preferredSupplierId: preferredSupplierId);
            await SeedConsumptionAsync(ingredient, totalConsumed: 300);

            var suggestions = await _orderSuggestionAppService.GetListAsync();
            var suggestion = suggestions.Single(s => s.IngredientDefinitionId == definition.Id);

            suggestion.SupplierId.ShouldBe(preferredSupplierId);
            suggestion.UnitPrice.ShouldBe(10m);
            suggestion.SelectionReason.ShouldBe((int)OrderSuggestionSupplierSelectionReason.PreferredSupplier);
        });
    }

    [Fact]
    public async Task Should_Fallback_To_Cheapest_Price_When_No_Preferred_Supplier()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var cheapSupplierId = await CreateSupplierAsync("Cheap Supplier 2", "SUP-OS-CHEAP2");
            var expensiveSupplierId = await CreateSupplierAsync("Expensive Supplier 2", "SUP-OS-EXP2");
            var definition = await CreateDefinitionAsync("Salatalık", "ING-OS-CUCUMBER");
            await CreatePriceAsync(cheapSupplierId, definition.Id, unitPrice: 8);
            await CreatePriceAsync(expensiveSupplierId, definition.Id, unitPrice: 15);

            var ingredient = await CreateIngredientAsync(definition, currentStock: 30, reorderPoint: 50, leadTimeDays: 5);
            await SeedConsumptionAsync(ingredient, totalConsumed: 300);

            var suggestions = await _orderSuggestionAppService.GetListAsync();
            var suggestion = suggestions.Single(s => s.IngredientDefinitionId == definition.Id);

            suggestion.SupplierId.ShouldBe(cheapSupplierId);
            suggestion.UnitPrice.ShouldBe(8m);
            suggestion.SelectionReason.ShouldBe((int)OrderSuggestionSupplierSelectionReason.CheapestPrice);
        });
    }

    [Fact]
    public async Task Should_Fallback_To_Cheapest_Price_When_Preferred_Supplier_Has_No_Current_Price()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var cheapSupplierId = await CreateSupplierAsync("Cheap Supplier 3", "SUP-OS-CHEAP3");
            var preferredWithoutPriceId = await CreateSupplierAsync("Priceless Preferred", "SUP-OS-NOPRICE");
            var definition = await CreateDefinitionAsync("Havuç", "ING-OS-CARROT1");
            await CreatePriceAsync(cheapSupplierId, definition.Id, unitPrice: 8);
            // preferredWithoutPriceId için hiç SupplierIngredient fiyatı YOK

            var ingredient = await CreateIngredientAsync(
                definition, currentStock: 30, reorderPoint: 50, leadTimeDays: 5, preferredSupplierId: preferredWithoutPriceId);
            await SeedConsumptionAsync(ingredient, totalConsumed: 300);

            var suggestions = await _orderSuggestionAppService.GetListAsync();
            var suggestion = suggestions.Single(s => s.IngredientDefinitionId == definition.Id);

            suggestion.SupplierId.ShouldBe(cheapSupplierId);
            suggestion.SelectionReason.ShouldBe((int)OrderSuggestionSupplierSelectionReason.PreferredSupplierHadNoCurrentPrice);
        });
    }

    [Fact]
    public async Task Should_Include_Ingredient_With_No_Supplier_Price_And_Flag_It()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var definition = await CreateDefinitionAsync("Maydanoz", "ING-OS-PARSLEY");
            // Hiçbir tedarikçide fiyat tanımlı değil

            var ingredient = await CreateIngredientAsync(definition, currentStock: 30, reorderPoint: 50, leadTimeDays: 5);
            await SeedConsumptionAsync(ingredient, totalConsumed: 300);

            var suggestions = await _orderSuggestionAppService.GetListAsync();
            var suggestion = suggestions.Single(s => s.IngredientDefinitionId == definition.Id);

            suggestion.SupplierId.ShouldBeNull();
            suggestion.UnitPrice.ShouldBeNull();
            suggestion.SelectionReason.ShouldBe((int)OrderSuggestionSupplierSelectionReason.NoSupplierPriceFound);
            suggestion.PurchaseUnitCode.ShouldBe("kg"); // base unit'e düşülür
        });
    }

    #endregion

    #region Yuvarlama ve minimum sipariş miktarı (REST-162)

    [Fact]
    public async Task Should_Round_Up_To_Purchase_Unit_And_Apply_Minimum_Order_Quantity()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var supplierId = await CreateSupplierAsync("Sack Supplier", "SUP-OS-SACK");
            var definition = await CreateDefinitionAsync("Pirinç", "ING-OS-RICE1");
            definition.AddUnitConversion(new UnitOfMeasure("sack", "25 kg Çuval", UnitType.Weight), conversionFactor: 25, isForPurchase: true);
            await _definitionRepository.UpdateAsync(definition, autoSave: true);

            await CreatePriceAsync(supplierId, definition.Id, unitPrice: 400, purchaseUnitCode: "sack", minimumOrderQuantity: 2);

            // TargetStockLevel yoluyla base öneri tam olarak 7.3 kg üretilir (27.3 - 20)
            await CreateIngredientAsync(definition, currentStock: 20, reorderPoint: 10, targetStockLevel: 27.3m);

            var suggestions = await _orderSuggestionAppService.GetListAsync();
            var suggestion = suggestions.Single(s => s.IngredientDefinitionId == definition.Id);

            suggestion.SuggestedBaseQuantity.ShouldBe(7.3m);
            suggestion.PurchaseUnitCode.ShouldBe("sack");
            // 7.3/25 = 0.292 çuval -> yukarı yuvarlanınca 1, ancak MOQ=2 olduğundan 2'ye yükseltilir
            suggestion.SuggestedPurchaseQuantity.ShouldBe(2m);
            suggestion.BaseUnitEquivalentAfterRounding.ShouldBe(50m);
            suggestion.AllowedPurchaseUnits.ShouldContain(unit =>
                unit.Code == "sack" && unit.ConversionFactor == 25m);
        });
    }

    #endregion

    #region REST-211 - Stok Görünürlük Kısıtı

    [Fact]
    public async Task Should_Exclude_Suggestion_When_Branch_Is_Hidden()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var definition = await CreateDefinitionAsync("Gizli Malzeme", "ING-OS-HIDDEN");
            var ingredient = await CreateIngredientAsync(definition, currentStock: 30, reorderPoint: 50, leadTimeDays: 5);
            await SeedConsumptionAsync(ingredient, totalConsumed: 300);

            _stockVisibilityGuard.SetHidden(_currentOu.Id!.Value, true);
            try
            {
                var suggestions = await _orderSuggestionAppService.GetListAsync();

                suggestions.ShouldNotContain(s => s.IngredientDefinitionId == definition.Id);
            }
            finally
            {
                _stockVisibilityGuard.SetHidden(_currentOu.Id!.Value, false);
            }
        });
    }

    [Fact]
    public async Task Should_Include_Suggestion_When_Branch_Is_Not_Hidden()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var definition = await CreateDefinitionAsync("Görünür Malzeme", "ING-OS-VISIBLE");
            var ingredient = await CreateIngredientAsync(definition, currentStock: 30, reorderPoint: 50, leadTimeDays: 5);
            await SeedConsumptionAsync(ingredient, totalConsumed: 300);

            var suggestions = await _orderSuggestionAppService.GetListAsync();

            suggestions.ShouldContain(s => s.IngredientDefinitionId == definition.Id);
        });
    }

    #endregion

    #region Siparişe dönüştürme (REST-163)

    [Fact]
    public async Task Should_Convert_Selected_Suggestions_Grouped_By_Supplier_Into_Separate_Draft_Orders()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var supplierAId = await CreateSupplierAsync("Convert Supplier A", "SUP-OS-CONVA");
            var supplierBId = await CreateSupplierAsync("Convert Supplier B", "SUP-OS-CONVB");
            var definition1 = await CreateDefinitionAsync("Malzeme 1", "ING-OS-CONV1");
            var definition2 = await CreateDefinitionAsync("Malzeme 2", "ING-OS-CONV2");
            var definition3 = await CreateDefinitionAsync("Malzeme 3", "ING-OS-CONV3");

            var input = new ConvertOrderSuggestionsToPurchaseOrdersDto
            {
                Lines =
                {
                    new OrderSuggestionLineInputDto { IngredientDefinitionId = definition1.Id, SupplierId = supplierAId, Quantity = 10, PurchaseUnitCode = "kg", UnitPrice = 5, TaxRate = 0, Currency = "TRY" },
                    new OrderSuggestionLineInputDto { IngredientDefinitionId = definition2.Id, SupplierId = supplierAId, Quantity = 20, PurchaseUnitCode = "kg", UnitPrice = 6, TaxRate = 0, Currency = "TRY" },
                    new OrderSuggestionLineInputDto { IngredientDefinitionId = definition3.Id, SupplierId = supplierBId, Quantity = 30, PurchaseUnitCode = "kg", UnitPrice = 7, TaxRate = 0, Currency = "TRY" }
                }
            };

            var orders = await _orderSuggestionAppService.ConvertToPurchaseOrdersAsync(input);

            orders.Count.ShouldBe(2);

            var orderA = orders.Single(o => o.SupplierId == supplierAId);
            orderA.Status.ShouldBe(1); // Draft
            orderA.Lines.Count.ShouldBe(2);

            var orderB = orders.Single(o => o.SupplierId == supplierBId);
            orderB.Status.ShouldBe(1); // Draft
            orderB.Lines.Count.ShouldBe(1);
            orderB.Lines.Single().Quantity.ShouldBe(30m);

            // Gerçekten kalıcı olmuş mu - PurchaseOrderAppService üzerinden yeniden okunabiliyor mu
            var reloaded = await _purchaseOrderAppService.GetAsync(orderA.Id);
            reloaded.Lines.Count.ShouldBe(2);
        });
    }

    [Fact]
    public async Task Should_Throw_When_Converting_With_No_Lines()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var exception = await Assert.ThrowsAsync<BusinessException>(async () =>
            {
                await _orderSuggestionAppService.ConvertToPurchaseOrdersAsync(new ConvertOrderSuggestionsToPurchaseOrdersDto());
            });

            exception.Code.ShouldBe("Inventory:OrderSuggestionConversionMustHaveAtLeastOneLine");
        });
    }

    #endregion
}
