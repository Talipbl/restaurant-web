using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Restaurant.Inventory.Dtos.IngredientDtos;
using Restaurant.Inventory.Dtos.SupplierDtos;
using Restaurant.Inventory.Entities;
using Restaurant.Inventory.Services;
using Restaurant.Inventory.Tests.Fakes;
using Restaurant.Recipes;
using Restaurant.Recipes.Repositories;
using Restaurant.Shared.Data;
using Restaurant.Shared.Organizations;
using Shouldly;
using Volo.Abp;
using Volo.Abp.Data;
using Volo.Abp.Domain.Entities;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Identity;
using Xunit;

namespace Restaurant.Inventory.Tests.ApplicationServices;

public class IngredientAppService_Tests : InventoryIntegrationTestBase
{
    private readonly IIngredientAppService _ingredientAppService;
    private readonly ISupplierAppService _supplierAppService;
    private readonly InventoryManager _inventoryManager;
    private readonly IRepository<Ingredient, Guid> _ingredientRepository;
    private readonly IRepository<OrganizationUnit, Guid> _organizationUnitRepository;
    private readonly ICurrentOrganizationUnit _currentOu;
    private readonly IDataFilter _dataFilter;
    private readonly FakeStockVisibilityGuard _stockVisibilityGuard;

    private static int _supplierIdentitySequence;

    public IngredientAppService_Tests()
    {
        _ingredientAppService = GetRequiredService<IIngredientAppService>();
        _supplierAppService = GetRequiredService<ISupplierAppService>();
        _inventoryManager = GetRequiredService<InventoryManager>();
        _ingredientRepository = GetRequiredService<IRepository<Ingredient, Guid>>();
        _organizationUnitRepository = GetRequiredService<IRepository<OrganizationUnit, Guid>>();
        _currentOu = GetRequiredService<ICurrentOrganizationUnit>();
        _dataFilter = GetRequiredService<IDataFilter>();
        _stockVisibilityGuard = (FakeStockVisibilityGuard)GetRequiredService<IStockVisibilityGuard>();

        // CreateAsync artık tenant'a ait TÜM OrganizationUnit'lar için stok kaydı açıyor (Faz B);
        // bu yüzden testlerde gerçek bir OrganizationUnit satırı olması gerekiyor (eskiden
        // rastgele bir Guid yeterliydi, çünkü OU varlığı hiç kontrol edilmiyordu).
        var defaultOu = CreateOrganizationUnitInstance("Test Branch", "1");
        _organizationUnitRepository.InsertAsync(defaultOu, autoSave: true).GetAwaiter().GetResult();

        _currentOu.Change(defaultOu.Id);
    }

    private static readonly System.Reflection.PropertyInfo CodePropertyInfo =
        typeof(OrganizationUnit).GetProperty(nameof(OrganizationUnit.Code))!;

    private static OrganizationUnit CreateOrganizationUnitInstance(string displayName, string code)
    {
        var ou = new OrganizationUnit(Guid.NewGuid(), displayName);
        CodePropertyInfo.SetValue(ou, code);
        return ou;
    }

    private int _nextOuCode = 2;

    private async Task<OrganizationUnit> CreateAdditionalOrganizationUnitAsync(string displayName = "Second Branch")
    {
        var ou = CreateOrganizationUnitInstance(displayName, (_nextOuCode++).ToString());
        return await _organizationUnitRepository.InsertAsync(ou, autoSave: true);
    }

    #region Create

    [Fact]
    public async Task Should_Create_Ingredient_When_Input_Is_Valid()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var dto = await _ingredientAppService.CreateAsync(NewIngredient("Tomato", "ING-TOM"));

            dto.ShouldNotBeNull();
            dto.Id.ShouldNotBe(Guid.Empty);
            dto.Name.ShouldBe("Tomato");
            dto.Code.ShouldBe("ING-TOM");
            dto.BaseUnitCode.ShouldBe("kg");
            dto.IsActive.ShouldBeTrue();
        });
    }

    [Fact]
    public async Task Definition_Lookup_Should_Return_Recipe_Units()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var input = NewIngredient("Recipe Unit Ingredient", "ING-RCP-UNIT");
            input.UnitConversions = new List<CreateIngredientUnitConversionDto>
            {
                new()
                {
                    UnitCode = "g",
                    ConversionFactor = 0.001m,
                    IsForPurchase = false,
                    IsForRecipe = true
                }
            };

            var created = await _ingredientAppService.CreateAsync(input);
            var lookup = await _ingredientAppService.GetDefinitionLookupAsync();
            var definition = lookup.Single(x => x.Id == created.IngredientDefinitionId);

            definition.RecipeUnitCodes.ShouldContain("kg");
            definition.RecipeUnitCodes.ShouldContain("g");
        });
    }

    [Fact]
    public async Task Should_Throw_When_Creating_Ingredient_With_Duplicate_Code()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            await _ingredientAppService.CreateAsync(NewIngredient("First", "DUP-ING"));

            var exception = await Assert.ThrowsAsync<BusinessException>(async () =>
            {
                await _ingredientAppService.CreateAsync(NewIngredient("Second", "DUP-ING"));
            });

            exception.Code.ShouldBe("Inventory:DuplicateIngredientCode");
        });
    }

    [Fact]
    public async Task Should_Throw_When_Creating_Ingredient_With_Unsupported_BaseUnit()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var input = NewIngredient("Bad Unit", "ING-BADUNIT");
            input.BaseUnitCode = "xyz";

            var exception = await Assert.ThrowsAsync<BusinessException>(async () =>
            {
                await _ingredientAppService.CreateAsync(input);
            });

            exception.Code.ShouldBe("Inventory:InvalidUnit");
        });
    }

    [Fact]
    public async Task Should_Create_Ingredient_With_Unit_Conversions()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var input = NewIngredient("Flour", "ING-FLOUR");
            input.UnitConversions = new List<CreateIngredientUnitConversionDto>
            {
                new() { UnitCode = "g", ConversionFactor = 0.001m, IsForPurchase = true, IsForRecipe = true }
            };

            var dto = await _ingredientAppService.CreateAsync(input);

            dto.UnitConversions.ShouldNotBeNull();
            dto.UnitConversions.Count.ShouldBe(1);
            dto.UnitConversions[0].UnitCode.ShouldBe("g");
        });
    }

    /// <summary>bkz. REST-179 kabul kriteri - IngredientDefinition üzerinde alerjen etiketleri/nutrisyon tanımlanabiliyor.</summary>
    [Fact]
    public async Task Should_Create_Ingredient_With_Allergens_And_Nutrition()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var input = NewIngredient("Wheat Flour", "ING-ALLERGEN-CREATE");
            input.AllergenNames = new List<string> { "Gluten", "Sesame" };
            input.CaloriesPerBaseUnit = 364m;
            input.ProteinPerBaseUnit = 10m;

            var dto = await _ingredientAppService.CreateAsync(input);

            dto.AllergenNames.ShouldBe(new List<string> { "Gluten", "Sesame" }, ignoreOrder: true);
            dto.CaloriesPerBaseUnit.ShouldBe(364m);
            dto.ProteinPerBaseUnit.ShouldBe(10m);
            dto.FatPerBaseUnit.ShouldBeNull();
        });
    }

    [Fact]
    public async Task Should_Update_Ingredient_Allergens_And_Nutrition()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var created = await _ingredientAppService.CreateAsync(NewIngredient("Milk", "ING-ALLERGEN-UPDATE"));
            created.AllergenNames.ShouldBeEmpty();

            var updateInput = new UpdateIngredientDto
            {
                Name = created.Name,
                UnitCost = created.UnitCost,
                Currency = created.Currency,
                ReorderPoint = created.ReorderPoint,
                AllergenNames = new List<string> { "Milk" },
                CaloriesPerBaseUnit = 42m
            };

            var updated = await _ingredientAppService.UpdateAsync(created.Id, updateInput);

            updated.AllergenNames.ShouldBe(new List<string> { "Milk" });
            updated.CaloriesPerBaseUnit.ShouldBe(42m);
        });
    }

    #endregion

    #region Get / GetList / Lookup

    [Fact]
    public async Task Should_Get_Ingredient_By_Id()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var created = await _ingredientAppService.CreateAsync(NewIngredient("Gettable", "ING-GET"));

            var fetched = await _ingredientAppService.GetAsync(created.Id);

            fetched.Id.ShouldBe(created.Id);
            fetched.Name.ShouldBe("Gettable");
        });
    }

    [Fact]
    public async Task Should_Throw_EntityNotFoundException_When_Ingredient_Does_Not_Exist()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var exception = await Record.ExceptionAsync(async () =>
            {
                await _ingredientAppService.GetAsync(Guid.NewGuid());
            });

            exception.ShouldNotBeNull();
            exception.ShouldBeAssignableTo<EntityNotFoundException>();
        });
    }

    [Fact]
    public async Task Should_Filter_List_By_IsActive()
    {
        // Not: Her ingredient AYRI bir WithUnitOfWorkAsync bloğunda oluşturuluyor. IngredientAppService
        // ortak (static) UnitOfMeasure.Kilogram gibi önceden tanımlı örnekleri kullanıyor; aynı DbContext
        // içinde bu paylaşılan value object'i birden fazla ingredient'a bağlamak EF Core'un owned-type
        // change tracker'ında "key alanı değiştirilemez" hatasına yol açıyor.
        var active = await WithUnitOfWorkAsync(async () =>
            await _ingredientAppService.CreateAsync(NewIngredient("Active Ing", "ING-ACT")));

        var inactive = await WithUnitOfWorkAsync(async () =>
            await _ingredientAppService.CreateAsync(NewIngredient("Inactive Ing", "ING-INACT")));

        await WithUnitOfWorkAsync(async () =>
        {
            await _ingredientAppService.DeactivateAsync(inactive.Id);

            var result = await _ingredientAppService.GetListAsync(new GetIngredientListDto { IsActive = true });

            result.Items.ShouldContain(i => i.Id == active.Id);
            result.Items.ShouldNotContain(i => i.Id == inactive.Id);
        });
    }

    [Fact]
    public async Task Should_Filter_List_By_IsBelowReorderPoint()
    {
        var lowStockDto = NewIngredient("Low Stock", "ING-LOW");
        lowStockDto.ReorderPoint = 100;
        var lowStock = await WithUnitOfWorkAsync(async () => await _ingredientAppService.CreateAsync(lowStockDto));

        var wellStockedDto = NewIngredient("Well Stocked", "ING-WELL");
        wellStockedDto.ReorderPoint = 0;
        await WithUnitOfWorkAsync(async () => await _ingredientAppService.CreateAsync(wellStockedDto));

        await WithUnitOfWorkAsync(async () =>
        {
            var result = await _ingredientAppService.GetListAsync(new GetIngredientListDto { IsBelowReorderPoint = true });

            result.Items.ShouldContain(i => i.Id == lowStock.Id);
        });
    }

    [Fact]
    public async Task Should_Get_Lookup_With_Active_Ingredients_Only()
    {
        var active = await WithUnitOfWorkAsync(async () =>
            await _ingredientAppService.CreateAsync(NewIngredient("Lookup Active", "ING-LKPA")));

        var inactive = await WithUnitOfWorkAsync(async () =>
            await _ingredientAppService.CreateAsync(NewIngredient("Lookup Inactive", "ING-LKPI")));

        await WithUnitOfWorkAsync(async () =>
        {
            await _ingredientAppService.DeactivateAsync(inactive.Id);

            var lookup = await _ingredientAppService.GetLookupAsync();

            lookup.ShouldContain(i => i.Id == active.Id);
            lookup.ShouldNotContain(i => i.Id == inactive.Id);
        });
    }

    #endregion

    #region GetLowStockListAsync (REST-73)

    [Fact]
    public async Task Should_Return_Low_Stock_Ingredient_With_Suggested_Order_Quantity_And_Supplier()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var supplier = await _supplierAppService.CreateAsync(NewSupplier("Acme Foods", "SUP-LOWSTOCK"));

            var input = NewIngredient("Low Stock Sup", "ING-LOWSUP");
            input.ReorderPoint = 100;
            input.TargetStockLevel = 150;
            input.PreferredSupplierId = supplier.Id;
            input.LeadTimeDays = 3;
            var created = await _ingredientAppService.CreateAsync(input);

            var result = await _ingredientAppService.GetLowStockListAsync();

            var lowStockItem = result.Single(i => i.Id == created.Id);
            lowStockItem.SuggestedOrderQuantity.ShouldBe(150m);
            lowStockItem.PreferredSupplierId.ShouldBe(supplier.Id);
            lowStockItem.PreferredSupplierName.ShouldBe("Acme Foods");
            lowStockItem.LeadTimeDays.ShouldBe(3);
        });
    }

    [Fact]
    public async Task Should_Not_Include_Well_Stocked_Ingredients_In_Low_Stock_List()
    {
        // Not: Create + AddStockAsync AYRI bir WithUnitOfWorkAsync bloğunda tamamlanıp
        // kaydedilmeli; aksi halde AddStockAsync'in Ingredient üzerindeki mutasyonu (explicit
        // UpdateAsync çağrısı yok, tracked entity + UoW sonu SaveChanges'e güveniyor) henüz DB'ye
        // yansımadan aynı blok içindeki SQL tabanlı GetLowStockListAsync sorgusu eski (stale)
        // CurrentStock değerini görür.
        var wellStocked = await WithUnitOfWorkAsync(async () =>
        {
            var created = await _ingredientAppService.CreateAsync(NewIngredient("Well Stocked Low", "ING-WELLLOW"));
            await _inventoryManager.AddStockAsync(created.Id, quantity: 50, unitCode: "kg", type: StockTransactionType.Purchase);
            return created;
        });

        await WithUnitOfWorkAsync(async () =>
        {
            var result = await _ingredientAppService.GetLowStockListAsync();

            result.ShouldNotContain(i => i.Id == wellStocked.Id);
        });
    }

    [Fact]
    public async Task Should_Only_Return_Low_Stock_Ingredients_For_Ambient_OrganizationUnit()
    {
        // Test host'ta IMultiOrganizationUnit filtresi varsayılan kapalı (bkz. InventoryTestsModule);
        // OU izolasyonunu doğrulayan testler bunu kendi içinde açar (Product/Recipe modül
        // testleriyle aynı desen).
        await WithUnitOfWorkAsync(async () =>
        {
            using (_dataFilter.Enable<IMultiOrganizationUnit>())
            {
                var input = NewIngredient("Current OU Low Stock", "ING-CUROU");
                input.ReorderPoint = 10;
                var currentOuIngredient = await _ingredientAppService.CreateAsync(input);

                var secondOu = await CreateAdditionalOrganizationUnitAsync();
                _currentOu.Change(secondOu.Id);

                var result = await _ingredientAppService.GetLowStockListAsync();

                result.ShouldNotContain(i => i.Id == currentOuIngredient.Id);
            }
        });
    }

    #endregion

    #region REST-211 - Stok Görünürlük Kısıtı

    [Fact]
    public async Task Should_Mask_CurrentStock_When_Branch_Is_Hidden_On_GetAsync()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var created = await _ingredientAppService.CreateAsync(NewIngredient("Hidden Get", "ING-HIDE-GET"));

            _stockVisibilityGuard.SetHidden(_currentOu.Id!.Value, true);
            try
            {
                var fetched = await _ingredientAppService.GetAsync(created.Id);

                fetched.CurrentStock.ShouldBeNull();
                fetched.TotalValue.ShouldBeNull();
                fetched.IsBelowReorderPoint.ShouldBeNull();
            }
            finally
            {
                _stockVisibilityGuard.SetHidden(_currentOu.Id!.Value, false);
            }
        });
    }

    [Fact]
    public async Task Should_Not_Mask_CurrentStock_When_Branch_Is_Not_Hidden_On_GetAsync()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var created = await _ingredientAppService.CreateAsync(NewIngredient("Visible Get", "ING-VIS-GET"));

            var fetched = await _ingredientAppService.GetAsync(created.Id);

            fetched.CurrentStock.ShouldNotBeNull();
            fetched.TotalValue.ShouldNotBeNull();
            fetched.IsBelowReorderPoint.ShouldNotBeNull();
        });
    }

    [Fact]
    public async Task Should_Mask_CurrentStock_When_Branch_Is_Hidden_On_GetListAsync()
    {
        var created = await WithUnitOfWorkAsync(async () =>
            await _ingredientAppService.CreateAsync(NewIngredient("Hidden List", "ING-HIDE-LIST")));

        await WithUnitOfWorkAsync(async () =>
        {
            _stockVisibilityGuard.SetHidden(_currentOu.Id!.Value, true);
            try
            {
                var result = await _ingredientAppService.GetListAsync(new GetIngredientListDto());

                var item = result.Items.Single(i => i.Id == created.Id);
                item.CurrentStock.ShouldBeNull();
            }
            finally
            {
                _stockVisibilityGuard.SetHidden(_currentOu.Id!.Value, false);
            }
        });
    }

    [Fact]
    public async Task Should_Exclude_Ingredient_From_LowStockList_When_Branch_Is_Hidden()
    {
        var input = NewIngredient("Hidden Low Stock", "ING-HIDE-LOW");
        input.ReorderPoint = 100;
        var created = await WithUnitOfWorkAsync(async () => await _ingredientAppService.CreateAsync(input));

        await WithUnitOfWorkAsync(async () =>
        {
            _stockVisibilityGuard.SetHidden(_currentOu.Id!.Value, true);
            try
            {
                var result = await _ingredientAppService.GetLowStockListAsync();

                result.ShouldNotContain(i => i.Id == created.Id);
            }
            finally
            {
                _stockVisibilityGuard.SetHidden(_currentOu.Id!.Value, false);
            }
        });
    }

    #endregion

    #region Update

    [Fact]
    public async Task Should_Update_Ingredient_Fields()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var created = await _ingredientAppService.CreateAsync(NewIngredient("Original", "ING-UPD"));

            var updated = await _ingredientAppService.UpdateAsync(created.Id, new UpdateIngredientDto
            {
                Name = "Updated Name",
                UnitCost = 12.5m,
                Currency = "TRY",
                ReorderPoint = 5,
                WastePercentage = 10
            });

            updated.Name.ShouldBe("Updated Name");
            updated.UnitCost.ShouldBe(12.5m);
            updated.ReorderPoint.ShouldBe(5);
        });
    }

    [Fact]
    public async Task Should_Update_OrganizationUnit_Scope_And_Return_It()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var created = await _ingredientAppService.CreateAsync(NewIngredient("Scoped Ingredient", "ING-SCOPE"));
            var secondOu = await CreateAdditionalOrganizationUnitAsync();

            var updated = await _ingredientAppService.UpdateAsync(created.Id, new UpdateIngredientDto
            {
                Name = created.Name,
                UnitCost = created.UnitCost,
                Currency = created.Currency,
                ReorderPoint = created.ReorderPoint,
                WastePercentage = created.WastePercentage,
                OrganizationUnitIds = new List<Guid> { _currentOu.Id!.Value, secondOu.Id }
            });

            updated.OrganizationUnitIds.Count.ShouldBe(2);
            updated.OrganizationUnitIds.ShouldContain(_currentOu.Id!.Value);
            updated.OrganizationUnitIds.ShouldContain(secondOu.Id);

            var stockRecords = await _ingredientRepository.GetListAsync(
                stock => stock.IngredientDefinitionId == created.IngredientDefinitionId);
            stockRecords.Count.ShouldBe(2);
            stockRecords.ShouldContain(stock => stock.OrganizationUnitId == secondOu.Id);

            var narrowed = await _ingredientAppService.UpdateAsync(created.Id, new UpdateIngredientDto
            {
                Name = created.Name,
                UnitCost = created.UnitCost,
                Currency = created.Currency,
                ReorderPoint = created.ReorderPoint,
                WastePercentage = created.WastePercentage,
                OrganizationUnitIds = new List<Guid> { _currentOu.Id!.Value }
            });

            narrowed.OrganizationUnitIds.ShouldBe(new List<Guid> { _currentOu.Id!.Value });
            stockRecords = await _ingredientRepository.GetListAsync(
                stock => stock.IngredientDefinitionId == created.IngredientDefinitionId);
            stockRecords.Count.ShouldBe(1);
            stockRecords[0].OrganizationUnitId.ShouldBe(_currentOu.Id!.Value);
        });
    }

    /// <summary>
    /// bkz. REST-345 - şube listeden çıkarılıp geri eklenince kartı silinmiş satırın türetilmiş
    /// kimliğiyle canlanır (yeni ekleme birincil anahtarda çakışırdı). Geri ekleme maliyet
    /// değişikliği sayılmaz: maliyet geçmişi yazılmaz.
    /// </summary>
    [Fact]
    public async Task Listeden_cikarilip_geri_eklenen_subenin_karti_ayni_kimlikle_canlanmali()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var created = await _ingredientAppService.CreateAsync(NewIngredient("Revived Ingredient", "ING-REVIVE"));
            var secondOu = await CreateAdditionalOrganizationUnitAsync();
            UpdateIngredientDto Scope(params Guid[] organizationUnitIds) => new()
            {
                Name = created.Name,
                UnitCost = created.UnitCost,
                Currency = created.Currency,
                ReorderPoint = created.ReorderPoint,
                WastePercentage = created.WastePercentage,
                OrganizationUnitIds = organizationUnitIds.ToList()
            };

            await _ingredientAppService.UpdateAsync(created.Id, Scope(_currentOu.Id!.Value, secondOu.Id));
            var secondCardId = (await _ingredientRepository.GetListAsync(stock =>
                stock.IngredientDefinitionId == created.IngredientDefinitionId && stock.OrganizationUnitId == secondOu.Id))
                .Single().Id;
            await _ingredientAppService.UpdateAsync(created.Id, Scope(_currentOu.Id!.Value));
            var costHistory = GetRequiredService<IRepository<IngredientCostHistory, Guid>>();
            var costHistoryBefore = await costHistory.CountAsync(x => x.IngredientDefinitionId == created.IngredientDefinitionId);

            await _ingredientAppService.UpdateAsync(created.Id, Scope(_currentOu.Id!.Value, secondOu.Id));

            using (GetRequiredService<IDataFilter>().Disable<ISoftDelete>())
            {
                var secondCards = await _ingredientRepository.GetListAsync(stock =>
                    stock.IngredientDefinitionId == created.IngredientDefinitionId && stock.OrganizationUnitId == secondOu.Id);
                secondCards.Count.ShouldBe(1);
                secondCards[0].Id.ShouldBe(secondCardId);
                secondCards[0].IsDeleted.ShouldBeFalse();
            }
            (await costHistory.CountAsync(x => x.IngredientDefinitionId == created.IngredientDefinitionId))
                .ShouldBe(costHistoryBefore);
        });
    }

    #endregion

    #region Delete / Activate / Deactivate

    [Fact]
    public async Task Should_Delete_Ingredient()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var created = await _ingredientAppService.CreateAsync(NewIngredient("To Delete", "ING-DEL"));

            await _ingredientAppService.DeleteAsync(created.Id);

            var exists = await _ingredientRepository.AnyAsync(i => i.Id == created.Id);
            exists.ShouldBeFalse();
        });
    }

    [Fact]
    public async Task Should_Activate_And_Deactivate_Ingredient()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var created = await _ingredientAppService.CreateAsync(NewIngredient("Togglable", "ING-TOG"));

            var deactivated = await _ingredientAppService.DeactivateAsync(created.Id);
            deactivated.IsActive.ShouldBeFalse();

            var reactivated = await _ingredientAppService.ActivateAsync(created.Id);
            reactivated.IsActive.ShouldBeTrue();
        });
    }

    /// <summary>
    /// REST-77: RecipeItem.IngredientDefinitionId aslında IngredientDefinition.Id'ye işaret ediyor - bu
    /// tanımı kullanan aktif bir reçete varsa, o tanımın bu şubedeki stok kaydı (Ingredient)
    /// silinemez; aksi halde reçete daha sonra IngredientDefinitionNotFound ile açılamaz hale gelir.
    /// </summary>
    [Fact]
    public async Task Should_Not_Delete_Ingredient_Used_In_Active_Recipe()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var created = await _ingredientAppService.CreateAsync(NewIngredient("Flour For Recipe", "ING-RCP-ACT"));

            var recipeRepository = GetRequiredService<IRecipeRepository>();
            var recipe = new Recipe(Guid.NewGuid(), Guid.NewGuid(), name: "Pizza Dough");
            recipe.AddItem(created.IngredientDefinitionId, 1, "kg");
            await recipeRepository.InsertAsync(recipe, autoSave: true);

            var exception = await Assert.ThrowsAsync<BusinessException>(async () =>
            {
                await _ingredientAppService.DeleteAsync(created.Id);
            });

            exception.Code.ShouldBe(InventoryErrorCodes.IngredientUsedInActiveRecipe);
            exception.Data["RecipeNames"].ShouldBe("Pizza Dough");

            var stillExists = await _ingredientRepository.AnyAsync(i => i.Id == created.Id);
            stillExists.ShouldBeTrue();
        });
    }

    /// <summary>
    /// Reçete pasifleştirilmişse (versiyon değişmiş, artık kullanılmıyor) malzeme silme engeli
    /// devreye girmemeli - yalnızca AKTİF reçeteler referans bütünlüğü açısından bağlayıcı.
    /// </summary>
    [Fact]
    public async Task Should_Delete_Ingredient_When_Referencing_Recipe_Is_Inactive()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var created = await _ingredientAppService.CreateAsync(NewIngredient("Flour Unused", "ING-RCP-INACT"));

            var recipeRepository = GetRequiredService<IRecipeRepository>();
            var recipe = new Recipe(Guid.NewGuid(), Guid.NewGuid(), name: "Old Dough");
            recipe.AddItem(created.IngredientDefinitionId, 1, "kg");
            recipe.Deactivate();
            await recipeRepository.InsertAsync(recipe, autoSave: true);

            await _ingredientAppService.DeleteAsync(created.Id);

            var exists = await _ingredientRepository.AnyAsync(i => i.Id == created.Id);
            exists.ShouldBeFalse();
        });
    }

    #endregion

    #region Bilinen hatalar (RED - şu anki kodda başarısız olması beklenir)

    /// <summary>
    /// CreateIngredientDto.WastePercentage [Range(0, 100)] ile 100 dahil kabul ediyor, ancak
    /// Ingredient.SetWasteRate wasteRate &gt;= 100 durumunda yakalanmamış bir ArgumentException
    /// fırlatıyor (temiz bir BusinessException yerine) - istemciye 500 olarak yansır.
    /// Bu test şu anki kodda BAŞARISIZ olması beklenir.
    /// </summary>
    [Fact]
    public async Task Should_Throw_BusinessException_Not_Unhandled_Exception_When_WastePercentage_Is_100()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var input = NewIngredient("Edge Waste", "ING-EDGEWASTE");
            input.WastePercentage = 100;

            var exception = await Record.ExceptionAsync(async () =>
            {
                await _ingredientAppService.CreateAsync(input);
            });

            exception.ShouldNotBeNull();
            exception.ShouldBeOfType<BusinessException>();
        });
    }

    /// <summary>
    /// IngredientAppService.CreateAsync hiçbir yerde ingredient.OrganizationUnitId set etmiyor
    /// (ICurrentOrganizationUnit enjekte edilmemiş); oluşturulan tüm ingredient'lar Guid.Empty
    /// OU ile kaydediliyor. Bu, WebDbContext'teki OU filtresi devredeyken ingredient'ların
    /// hiçbir şubede görünmemesine yol açar.
    /// Bu test şu anki kodda BAŞARISIZ olması beklenir.
    /// </summary>
    [Fact]
    public async Task Should_Set_OrganizationUnitId_From_Current_Organization_Unit_On_Create()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var secondOu = await CreateAdditionalOrganizationUnitAsync();
            _currentOu.Change(secondOu.Id);

            var created = await _ingredientAppService.CreateAsync(NewIngredient("OU Ingredient", "ING-OU"));

            var entity = await _ingredientRepository.GetAsync(created.Id);
            entity.OrganizationUnitId.ShouldBe(secondOu.Id);
        });
    }

    /// <summary>
    /// Varsayılan davranış: OrganizationUnitIds belirtilmezse stok kaydı SADECE oluşturanın o anki
    /// şubesinde açılır - bir şube kendi hammaddesini eklerken bu otomatik olarak başka hiçbir
    /// şubeye yayılmaz.
    /// </summary>
    [Fact]
    public async Task Should_Only_Create_Stock_Record_In_Current_Branch_By_Default()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var secondOu = await CreateAdditionalOrganizationUnitAsync();

            var created = await _ingredientAppService.CreateAsync(NewIngredient("Single Branch Ingredient", "ING-SINGLE"));

            var stockRecords = await _ingredientRepository.GetListAsync(
                i => i.IngredientDefinitionId == created.IngredientDefinitionId);

            stockRecords.Count.ShouldBe(1);
            stockRecords.ShouldContain(s => s.OrganizationUnitId == _currentOu.Id!.Value);
            stockRecords.ShouldNotContain(s => s.OrganizationUnitId == secondOu.Id);
        });
    }

    /// <summary>
    /// OrganizationUnitIds açıkça birden fazla şube ile verilirse (ör. merkez operatör), stok
    /// kaydı TAM OLARAK o seçilen şubelerde açılır.
    /// </summary>
    [Fact]
    public async Task Should_Create_Stock_Record_In_Explicitly_Selected_OrganizationUnits()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var secondOu = await CreateAdditionalOrganizationUnitAsync();

            var input = NewIngredient("Multi Branch Ingredient", "ING-MULTI");
            input.OrganizationUnitIds = new List<Guid> { _currentOu.Id!.Value, secondOu.Id };

            var created = await _ingredientAppService.CreateAsync(input);

            created.OrganizationUnitIds.Count.ShouldBe(2);
            created.OrganizationUnitIds.ShouldContain(_currentOu.Id!.Value);
            created.OrganizationUnitIds.ShouldContain(secondOu.Id);

            var loaded = await _ingredientAppService.GetAsync(created.Id);
            loaded.OrganizationUnitIds.Count.ShouldBe(2);
            loaded.OrganizationUnitIds.ShouldContain(_currentOu.Id!.Value);
            loaded.OrganizationUnitIds.ShouldContain(secondOu.Id);

            var stockRecords = await _ingredientRepository.GetListAsync(
                i => i.IngredientDefinitionId == created.IngredientDefinitionId);

            stockRecords.Count.ShouldBe(2);
            stockRecords.ShouldContain(s => s.OrganizationUnitId == _currentOu.Id!.Value);
            stockRecords.ShouldContain(s => s.OrganizationUnitId == secondOu.Id);
        });
    }

    [Fact]
    public async Task Should_Throw_When_Explicit_OrganizationUnitIds_Contains_NonExistent_Id()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var input = NewIngredient("Bad OU Ingredient", "ING-BADOU");
            input.OrganizationUnitIds = new List<Guid> { Guid.NewGuid() };

            var exception = await Assert.ThrowsAsync<BusinessException>(async () =>
            {
                await _ingredientAppService.CreateAsync(input);
            });

            exception.Code.ShouldBe("Inventory:OrganizationUnitNotFound");
        });
    }

    #endregion

    #region Helpers

    private static CreateIngredientDto NewIngredient(string name, string code, decimal unitCost = 10m)
    {
        return new CreateIngredientDto
        {
            Name = name,
            Code = code,
            BaseUnitCode = "kg",
            UnitCost = unitCost,
            Currency = "TRY",
            ReorderPoint = 0,
            WastePercentage = 0
        };
    }

    private static CreateSupplierDto NewSupplier(string title, string code)
    {
        return new CreateSupplierDto
        {
            Title = title,
            Code = code,
            IdentityNumber = NextSupplierIdentityNumber()
        };
    }

    private static string NextSupplierIdentityNumber()
    {
        var sequence = System.Threading.Interlocked.Increment(ref _supplierIdentitySequence);
        return (20000000000L + sequence).ToString();
    }

    #endregion
}
