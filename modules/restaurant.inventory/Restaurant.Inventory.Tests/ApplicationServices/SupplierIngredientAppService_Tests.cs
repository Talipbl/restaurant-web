using System;
using System.Linq;
using System.Threading.Tasks;
using Restaurant.Inventory.Dtos.SupplierDtos;
using Restaurant.Inventory.Dtos.SupplierIngredientDtos;
using Restaurant.Inventory.Entities;
using Restaurant.Inventory.Services;
using Shouldly;
using Volo.Abp;
using Volo.Abp.Domain.Repositories;
using Xunit;

namespace Restaurant.Inventory.Tests.ApplicationServices;

public class SupplierIngredientAppService_Tests : InventoryIntegrationTestBase
{
    private readonly ISupplierIngredientAppService _supplierIngredientAppService;
    private readonly ISupplierAppService _supplierAppService;
    private readonly IRepository<IngredientDefinition, Guid> _definitionRepository;
    private readonly IRepository<Ingredient, Guid> _ingredientRepository;
    private readonly IRepository<SupplierIngredient, Guid> _supplierIngredientRepository;

    private static int _identitySequence;

    public SupplierIngredientAppService_Tests()
    {
        _supplierIngredientAppService = GetRequiredService<ISupplierIngredientAppService>();
        _supplierAppService = GetRequiredService<ISupplierAppService>();
        _definitionRepository = GetRequiredService<IRepository<IngredientDefinition, Guid>>();
        _ingredientRepository = GetRequiredService<IRepository<Ingredient, Guid>>();
        _supplierIngredientRepository = GetRequiredService<IRepository<SupplierIngredient, Guid>>();
    }

    #region Create

    [Fact]
    public async Task Should_Create_SupplierIngredient_When_Input_Is_Valid()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var supplierId = await CreateSupplierAsync("Acme Foods", "SUP-SI-ACME");
            var definition = await CreateDefinitionAsync("Un", "ING-SI-FLOUR");

            var dto = await _supplierIngredientAppService.CreateAsync(new CreateSupplierIngredientDto
            {
                SupplierId = supplierId,
                IngredientDefinitionId = definition.Id,
                UnitPrice = 100,
                TaxRate = 10,
                Currency = "TRY",
                PurchaseUnitCode = "kg",
                ValidFrom = new DateTime(2026, 1, 1)
            });

            dto.ShouldNotBeNull();
            dto.Id.ShouldNotBe(Guid.Empty);
            dto.SupplierTitle.ShouldBe("Acme Foods");
            dto.IngredientName.ShouldBe("Un");
            dto.IngredientCode.ShouldBe("ING-SI-FLOUR");
            dto.BaseUnitCode.ShouldBe("kg");
            dto.UnitPrice.ShouldBe(100);
            dto.TaxRate.ShouldBe(10);
            dto.ValidTo.ShouldBeNull();
            dto.IsActive.ShouldBeTrue();
        });
    }

    [Fact]
    public async Task Should_Throw_When_PurchaseUnit_Is_Not_Supported_By_Ingredient()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var supplierId = await CreateSupplierAsync("Bad Unit Supplier", "SUP-SI-BADUNIT");
            var definition = await CreateDefinitionAsync("Şeker", "ING-SI-SUGAR");

            var exception = await Assert.ThrowsAsync<BusinessException>(async () =>
            {
                await _supplierIngredientAppService.CreateAsync(new CreateSupplierIngredientDto
                {
                    SupplierId = supplierId,
                    IngredientDefinitionId = definition.Id,
                    UnitPrice = 50,
                    TaxRate = 1,
                    Currency = "TRY",
                    PurchaseUnitCode = "lt", // definition sadece kg destekliyor
                    ValidFrom = new DateTime(2026, 1, 1)
                });
            });

            exception.Code.ShouldBe("Inventory:InvalidPurchaseUnitForIngredient");
        });
    }

    [Fact]
    public async Task Should_Throw_When_Date_Range_Overlaps_With_Existing_Price()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var supplierId = await CreateSupplierAsync("Overlap Supplier", "SUP-SI-OVERLAP");
            var definition = await CreateDefinitionAsync("Zeytinyağı", "ING-SI-OIL");

            await _supplierIngredientAppService.CreateAsync(NewPrice(supplierId, definition.Id, new DateTime(2026, 1, 1)));

            var exception = await Assert.ThrowsAsync<BusinessException>(async () =>
            {
                // Aynı gün başlayan ikinci fiyat - açık uçlu ilkiyle çakışıyor, otomatik kapatma
                // yalnızca yeni fiyat ÖNCEKİNDEN SONRA başladığında devreye girer (bkz. REST-150).
                await _supplierIngredientAppService.CreateAsync(NewPrice(supplierId, definition.Id, new DateTime(2026, 1, 1)));
            });

            exception.Code.ShouldBe("Inventory:OverlappingSupplierIngredientPriceRange");
        });
    }

    [Fact]
    public async Task Should_AutoClose_Previous_OpenEnded_Price_When_New_Price_Starts_Later()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var supplierId = await CreateSupplierAsync("AutoClose Supplier", "SUP-SI-AUTOCLOSE");
            var definition = await CreateDefinitionAsync("Domates", "ING-SI-TOMATO");

            var first = await _supplierIngredientAppService.CreateAsync(NewPrice(supplierId, definition.Id, new DateTime(2026, 1, 1)));

            await _supplierIngredientAppService.CreateAsync(NewPrice(supplierId, definition.Id, new DateTime(2026, 6, 1)));

            var closedFirst = await _supplierIngredientAppService.GetAsync(first.Id);
            closedFirst.ValidTo.ShouldBe(new DateTime(2026, 5, 31));

            var list = await _supplierIngredientAppService.GetListAsync(new GetSupplierIngredientListDto
            {
                SupplierId = supplierId,
                IngredientDefinitionId = definition.Id
            });
            list.TotalCount.ShouldBe(2);
        });
    }

    #endregion

    #region Price comparison

    [Fact]
    public async Task Should_Compare_Supplier_Prices_Normalized_By_Base_Unit()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var definition = await CreateDefinitionAsync(
                "Karşılaştırma Malzemesi",
                "ING-SI-COMPARE",
                alternativeUnit: UnitOfMeasure.Gram);

            var cheaperSupplierId = await CreateSupplierAsync("Ucuz Tedarikçi", "SUP-SI-CHEAP");
            var pricierSupplierId = await CreateSupplierAsync("Pahalı Tedarikçi", "SUP-SI-PRICEY");

            // 18 TRY / kg
            await _supplierIngredientAppService.CreateAsync(new CreateSupplierIngredientDto
            {
                SupplierId = cheaperSupplierId,
                IngredientDefinitionId = definition.Id,
                UnitPrice = 18,
                TaxRate = 0,
                Currency = "TRY",
                PurchaseUnitCode = "kg",
                ValidFrom = new DateTime(2026, 1, 1)
            });

            // 0.025 TRY / g == 25 TRY / kg
            await _supplierIngredientAppService.CreateAsync(new CreateSupplierIngredientDto
            {
                SupplierId = pricierSupplierId,
                IngredientDefinitionId = definition.Id,
                UnitPrice = 0.025m,
                TaxRate = 0,
                Currency = "TRY",
                PurchaseUnitCode = "g",
                ValidFrom = new DateTime(2026, 1, 1)
            });

            var comparison = await _supplierIngredientAppService.GetPriceComparisonAsync(definition.Id, new DateTime(2026, 3, 1));

            comparison.Count.ShouldBe(2);
            comparison[0].SupplierId.ShouldBe(cheaperSupplierId);
            comparison[0].NormalizedPricePerBaseUnit.ShouldBe(18);
            comparison[1].SupplierId.ShouldBe(pricierSupplierId);
            comparison[1].NormalizedPricePerBaseUnit.ShouldBe(25);
        });
    }

    [Fact]
    public async Task Should_Throw_When_Multiple_Current_Prices_Exist_For_Same_Supplier()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var supplierId = await CreateSupplierAsync("Corrupt Data Supplier", "SUP-SI-CORRUPT");
            var definition = await CreateDefinitionAsync("Süt", "ING-SI-MILK");

            // Domain kuralını (AppService'teki çakışma kontrolü) atlayıp doğrudan repository ile
            // veri bütünlüğü ihlali senaryosu simüle ediliyor.
            await InsertPriceDirectlyAsync(supplierId, definition.Id, new DateTime(2026, 1, 1), null);
            await InsertPriceDirectlyAsync(supplierId, definition.Id, new DateTime(2026, 1, 1), null);

            var exception = await Assert.ThrowsAsync<BusinessException>(async () =>
            {
                await _supplierIngredientAppService.GetPriceComparisonAsync(definition.Id, new DateTime(2026, 3, 1));
            });

            exception.Code.ShouldBe("Inventory:MultipleCurrentSupplierIngredientPricesFound");
        });
    }

    #endregion

    #region Currency validation for Ingredient application

    [Fact]
    public async Task Should_Return_Null_When_Ingredient_Has_No_Preferred_Supplier()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var definition = await CreateDefinitionAsync("Tuz", "ING-SI-SALT");
            var ingredient = await InsertIngredientAsync(definition.Id, currency: "TRY", preferredSupplierId: null);

            var result = await _supplierIngredientAppService.GetCurrentPriceForIngredientAsync(ingredient.Id);

            result.ShouldBeNull();
        });
    }

    [Fact]
    public async Task Should_Throw_When_Price_Currency_Does_Not_Match_Ingredient_Currency()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var supplierId = await CreateSupplierAsync("Currency Mismatch Supplier", "SUP-SI-CURMISMATCH");
            var definition = await CreateDefinitionAsync("Kahve", "ING-SI-COFFEE");
            var ingredient = await InsertIngredientAsync(definition.Id, currency: "USD", preferredSupplierId: supplierId);

            await _supplierIngredientAppService.CreateAsync(new CreateSupplierIngredientDto
            {
                SupplierId = supplierId,
                IngredientDefinitionId = definition.Id,
                UnitPrice = 30,
                TaxRate = 0,
                Currency = "TRY",
                PurchaseUnitCode = "kg",
                ValidFrom = new DateTime(2026, 1, 1)
            });

            var exception = await Assert.ThrowsAsync<BusinessException>(async () =>
            {
                await _supplierIngredientAppService.GetCurrentPriceForIngredientAsync(ingredient.Id, new DateTime(2026, 3, 1));
            });

            exception.Code.ShouldBe("Inventory:SupplierIngredientCurrencyMismatch");
        });
    }

    [Fact]
    public async Task Should_Return_Price_When_Currency_Matches_Ingredient_Currency()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var supplierId = await CreateSupplierAsync("Currency Match Supplier", "SUP-SI-CURMATCH");
            var definition = await CreateDefinitionAsync("Çay", "ING-SI-TEA");
            var ingredient = await InsertIngredientAsync(definition.Id, currency: "TRY", preferredSupplierId: supplierId);

            var created = await _supplierIngredientAppService.CreateAsync(new CreateSupplierIngredientDto
            {
                SupplierId = supplierId,
                IngredientDefinitionId = definition.Id,
                UnitPrice = 45,
                TaxRate = 0,
                Currency = "TRY",
                PurchaseUnitCode = "kg",
                ValidFrom = new DateTime(2026, 1, 1)
            });

            var result = await _supplierIngredientAppService.GetCurrentPriceForIngredientAsync(ingredient.Id, new DateTime(2026, 3, 1));

            result.ShouldNotBeNull();
            result!.Id.ShouldBe(created.Id);
        });
    }

    #endregion

    #region Delete

    [Fact]
    public async Task Should_Delete_SupplierIngredient()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var supplierId = await CreateSupplierAsync("To Delete Supplier", "SUP-SI-DEL");
            var definition = await CreateDefinitionAsync("Silinecek Malzeme", "ING-SI-DEL");

            var created = await _supplierIngredientAppService.CreateAsync(NewPrice(supplierId, definition.Id, new DateTime(2026, 1, 1)));

            await _supplierIngredientAppService.DeleteAsync(created.Id);

            var exists = await _supplierIngredientRepository.AnyAsync(x => x.Id == created.Id);
            exists.ShouldBeFalse();
        });
    }

    #endregion

    #region Helpers

    private CreateSupplierIngredientDto NewPrice(Guid supplierId, Guid definitionId, DateTime validFrom, DateTime? validTo = null)
    {
        return new CreateSupplierIngredientDto
        {
            SupplierId = supplierId,
            IngredientDefinitionId = definitionId,
            UnitPrice = 10,
            TaxRate = 1,
            Currency = "TRY",
            PurchaseUnitCode = "kg",
            ValidFrom = validFrom,
            ValidTo = validTo
        };
    }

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

    private async Task<IngredientDefinition> CreateDefinitionAsync(
        string name,
        string code,
        UnitOfMeasure? alternativeUnit = null)
    {
        var definition = new IngredientDefinition(Guid.NewGuid(), name, code, UnitOfMeasure.Kilogram);

        if (alternativeUnit != null)
        {
            definition.AddUnitConversion(alternativeUnit, conversionFactor: null, isForPurchase: true, isForRecipe: true);
        }

        return await _definitionRepository.InsertAsync(definition, autoSave: true);
    }

    private async Task<Ingredient> InsertIngredientAsync(Guid definitionId, string currency, Guid? preferredSupplierId)
    {
        var ingredient = new Ingredient(Guid.NewGuid(), definitionId, unitCost: 1, currency: currency)
        {
            OrganizationUnitId = Guid.NewGuid()
        };

        ingredient.SetPreferredSupplier(preferredSupplierId);

        return await _ingredientRepository.InsertAsync(ingredient, autoSave: true);
    }

    private async Task InsertPriceDirectlyAsync(Guid supplierId, Guid definitionId, DateTime validFrom, DateTime? validTo)
    {
        var price = new SupplierIngredient(
            Guid.NewGuid(),
            supplierId,
            definitionId,
            unitPrice: 10,
            taxRate: 1,
            currency: "TRY",
            purchaseUnitCode: "kg",
            validFrom: validFrom,
            validTo: validTo
        );

        await _supplierIngredientRepository.InsertAsync(price, autoSave: true);
    }

    private static string NextIdentityNumber()
    {
        var sequence = System.Threading.Interlocked.Increment(ref _identitySequence);
        return (20000000000L + sequence).ToString();
    }

    #endregion
}
