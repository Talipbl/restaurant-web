using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Restaurant.Inventory;
using Restaurant.Inventory.Entities;
using Restaurant.Products.Entities;
using Restaurant.Recipes.Dtos;
using Restaurant.Recipes.Services;
using Restaurant.Shared.Data;
using Restaurant.Shared.Organizations;
using Shouldly;
using Volo.Abp;
using Volo.Abp.Data;
using Volo.Abp.Domain.Entities;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Identity;
using Xunit;

namespace Restaurant.Recipes.Tests.ApplicationServices;

/// <summary>
/// RecipeAppService, Product ve Ingredient modüllerine cross-module bağımlı olduğundan
/// bu testler gerçek Product/Ingredient repository'lerini kullanır (bkz. RecipeTestsModule -
/// ProductDbContext ve InventoryDbContext, RecipeDbContext ile aynı SQLite bağlantısını paylaşır).
/// </summary>
public class RecipeAppService_Tests : RecipeIntegrationTestBase
{
    private readonly IRecipeAppService _recipeAppService;
    private readonly IRepository<Recipe, Guid> _recipeRepository;
    private readonly IRepository<Product, Guid> _productRepository;
    private readonly IRepository<ProductVariant, Guid> _productVariantRepository;
    private readonly IRepository<ProductOrganizationUnit, Guid> _productOrganizationUnitRepository;
    private readonly IRepository<ProductCategory, Guid> _categoryRepository;
    private readonly IRepository<Ingredient, Guid> _ingredientRepository;
    private readonly IRepository<IngredientDefinition, Guid> _ingredientDefinitionRepository;
    private readonly IRepository<OrganizationUnit, Guid> _organizationUnitRepository;
    private readonly ICurrentOrganizationUnit _currentOu;
    private readonly IDataFilter _dataFilter;
    private readonly QueryCountInterceptor _queryCounter;

    public RecipeAppService_Tests()
    {
        _recipeAppService = GetRequiredService<IRecipeAppService>();
        _recipeRepository = GetRequiredService<IRepository<Recipe, Guid>>();
        _productRepository = GetRequiredService<IRepository<Product, Guid>>();
        _productVariantRepository = GetRequiredService<IRepository<ProductVariant, Guid>>();
        _productOrganizationUnitRepository = GetRequiredService<IRepository<ProductOrganizationUnit, Guid>>();
        _categoryRepository = GetRequiredService<IRepository<ProductCategory, Guid>>();
        _ingredientRepository = GetRequiredService<IRepository<Ingredient, Guid>>();
        _ingredientDefinitionRepository = GetRequiredService<IRepository<IngredientDefinition, Guid>>();
        _organizationUnitRepository = GetRequiredService<IRepository<OrganizationUnit, Guid>>();
        _currentOu = GetRequiredService<ICurrentOrganizationUnit>();
        _dataFilter = GetRequiredService<IDataFilter>();
        _queryCounter = GetRequiredService<QueryCountInterceptor>();

        // CreateAsync artık (ApplyToAllOrganizationUnits=false iken) bir OU seçili olmasını VE bu
        // OU'nun gerçekten var olmasını zorunlu kılıyor (bkz. ValidateRecipeScopeAsync); rastgele
        // bir Guid yeterli değil, OrganizationUnit tablosunda gerçekten kayıtlı olmalı. OU
        // izolasyonunu özel olarak test etmeyen testler için varsayılan bir şube burada oluşturulup
        // seçili tutuluyor.
        var defaultOu = WithUnitOfWorkAsync(() => CreateTestOrganizationUnitAsync("Default Test Branch"))
            .GetAwaiter().GetResult();
        _currentOu.Change(defaultOu.Id);
    }

    #region Create

    [Fact]
    public async Task Should_Create_Recipe_When_Input_Is_Valid()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var product = await CreateTestProductAsync();
            var ingredient = await CreateTestIngredientAsync("Flour", "ING-FLOUR", unitCost: 5m);

            var dto = await _recipeAppService.CreateAsync(new CreateRecipeDto
            {
                OutputProductVariantId = product.Id,
                Name = "Test Recipe",
                PortionSize = 1,
                PortionUnit = "pcs",
                Items = new List<CreateRecipeItemDto>
                {
                    new() { IngredientDefinitionId = ingredient.Id, Quantity = 100, UnitCode = "g" }
                }
            });

            dto.ShouldNotBeNull();
            dto.Id.ShouldNotBe(Guid.Empty);
            dto.OutputProductVariantId.ShouldBe(product.Id);
            dto.OutputProductName.ShouldBe("Test Product"); // bkz. REST-203 - varsayılan varyantın Name'i null, gösterilen isim sahibi Product'ın adı
            dto.Items.Count.ShouldBe(1);
            dto.Items[0].IngredientName.ShouldBe("Flour");
            dto.IsActive.ShouldBeTrue();
        });
    }

    [Fact]
    public async Task Should_Throw_When_Creating_Recipe_With_NonExistent_Product()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var ingredient = await CreateTestIngredientAsync("Sugar", "ING-SUGAR", unitCost: 3m);

            var exception = await Record.ExceptionAsync(async () =>
            {
                await _recipeAppService.CreateAsync(new CreateRecipeDto
                {
                    OutputProductVariantId = Guid.NewGuid(),
                    PortionSize = 1,
                    PortionUnit = "pcs",
                    Items = new List<CreateRecipeItemDto>
                    {
                        new() { IngredientDefinitionId = ingredient.Id, Quantity = 10, UnitCode = "g" }
                    }
                });
            });

            exception.ShouldNotBeNull();
            exception.ShouldBeAssignableTo<EntityNotFoundException>();
        });
    }

    [Fact]
    public async Task Should_Throw_When_Creating_Recipe_With_NonExistent_Ingredient()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var product = await CreateTestProductAsync();

            var exception = await Assert.ThrowsAsync<BusinessException>(async () =>
            {
                await _recipeAppService.CreateAsync(new CreateRecipeDto
                {
                    OutputProductVariantId = product.Id,
                    PortionSize = 1,
                    PortionUnit = "pcs",
                    Items = new List<CreateRecipeItemDto>
                    {
                        new() { IngredientDefinitionId = Guid.NewGuid(), Quantity = 10, UnitCode = "g" }
                    }
                });
            });

            exception.Code.ShouldBe("Recipe:InvalidIngredients");
        });
    }

    /// <summary>
    /// Madde 1: Reçete oluşturma yalnızca IngredientDefinition üzerinden yapısal doğrulama
    /// yapar, şube stok kaydının aktif/pasif durumuna bakmaz - bu artık yalnızca maliyet
    /// hesaplanırken (CalculateCostAsync) kontrol edilir.
    /// </summary>
    [Fact]
    public async Task Should_Create_Recipe_With_Inactive_Ingredient_But_Throw_When_Calculating_Cost()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var product = await CreateTestProductAsync();
            var ingredient = await CreateTestIngredientAsync("Inactive Ingredient", "ING-INACT", unitCost: 2m);
            var stock = await GetStockAsync(ingredient.Id);
            stock.Deactivate();
            await _ingredientRepository.UpdateAsync(stock, autoSave: true);

            var dto = await _recipeAppService.CreateAsync(new CreateRecipeDto
            {
                OutputProductVariantId = product.Id,
                PortionSize = 1,
                PortionUnit = "pcs",
                Items = new List<CreateRecipeItemDto>
                {
                    new() { IngredientDefinitionId = ingredient.Id, Quantity = 10, UnitCode = "g" }
                }
            });

            dto.ShouldNotBeNull();

            var exception = await Assert.ThrowsAsync<BusinessException>(async () =>
            {
                await _recipeAppService.CalculateCostAsync(dto.Id);
            });

            exception.Code.ShouldBe("Recipe:InactiveIngredient");
        });
    }

    [Fact]
    public async Task Should_Throw_When_Creating_Recipe_With_Invalid_UnitCode_For_Ingredient()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var product = await CreateTestProductAsync();
            var ingredient = await CreateTestIngredientAsync("Milk", "ING-MILK", unitCost: 4m);

            var exception = await Assert.ThrowsAsync<BusinessException>(async () =>
            {
                await _recipeAppService.CreateAsync(new CreateRecipeDto
                {
                    OutputProductVariantId = product.Id,
                    PortionSize = 1,
                    PortionUnit = "pcs",
                    Items = new List<CreateRecipeItemDto>
                    {
                        new() { IngredientDefinitionId = ingredient.Id, Quantity = 10, UnitCode = "invalid" }
                    }
                });
            });

            exception.Code.ShouldBe("Recipe:InvalidUnit");
        });
    }

    /// <summary>
    /// Madde 1: Karışık para birimi kontrolü bir maliyet hesaplama kuralı - reçete oluşturmayı
    /// engellemez, yalnızca CalculateCostAsync sırasında tetiklenir.
    /// </summary>
    [Fact]
    public async Task Should_Create_Recipe_With_Mixed_Currency_But_Throw_When_Calculating_Cost()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var product = await CreateTestProductAsync();
            var tryIngredient = await CreateTestIngredientAsync("TRY Ingredient", "ING-TRY", unitCost: 5m, currency: "TRY");
            var usdIngredient = await CreateTestIngredientAsync("USD Ingredient", "ING-USD", unitCost: 5m, currency: "USD");

            var dto = await _recipeAppService.CreateAsync(new CreateRecipeDto
            {
                OutputProductVariantId = product.Id,
                PortionSize = 1,
                PortionUnit = "pcs",
                Items = new List<CreateRecipeItemDto>
                {
                    new() { IngredientDefinitionId = tryIngredient.Id, Quantity = 10, UnitCode = "g" },
                    new() { IngredientDefinitionId = usdIngredient.Id, Quantity = 10, UnitCode = "g" }
                }
            });

            dto.ShouldNotBeNull();

            var exception = await Assert.ThrowsAsync<BusinessException>(async () =>
            {
                await _recipeAppService.CalculateCostAsync(dto.Id);
            });

            exception.Code.ShouldBe("Recipe:MixedCurrency");
        });
    }

    /// <summary>
    /// Fire oranı formülü: EP_Cost = AP_Cost / (1 - waste/100).
    /// 100g * 10 TRY/g = 1000 TRY; %20 fire ile 1000 / 0.8 = 1250 TRY.
    /// </summary>
    [Fact]
    public async Task Should_Calculate_Cost_Correctly_With_Waste_Rate()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var product = await CreateTestProductAsync();
            var ingredient = await CreateTestIngredientAsync("Wasteful Ingredient", "ING-WASTE", unitCost: 10m, wasteRate: 20m);

            var dto = await _recipeAppService.CreateAsync(new CreateRecipeDto
            {
                OutputProductVariantId = product.Id,
                PortionSize = 1,
                PortionUnit = "pcs",
                Items = new List<CreateRecipeItemDto>
                {
                    new() { IngredientDefinitionId = ingredient.Id, Quantity = 100, UnitCode = "g" }
                }
            });

            var costDto = await _recipeAppService.CalculateCostAsync(dto.Id);

            costDto.TotalCost.ShouldBe(1250m);
            costDto.CostPerPortion.ShouldBe(1250m);
            costDto.ItemCosts.Single().TotalCost.ShouldBe(1250m);
            costDto.ItemCosts.Single().UnitCost.ShouldBe(10m);
            costDto.ItemCosts.Single().WastePercentage.ShouldBe(20m);
        });
    }

    /// <summary>
    /// Madde 1: Reçete oluşturma artık Product.Cost'u OTOMATİK güncellemiyor - maliyet
    /// hesaplama/senkronizasyon açıkça CalculateCostAsync/UpdateProductCostFromRecipeAsync
    /// ile tetiklenmeli (bkz. Should_Update_Product_Cost_From_Recipe_Endpoint).
    /// </summary>
    [Fact]
    public async Task Should_Not_Update_Product_Cost_When_Creating_Recipe()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var product = await CreateTestProductAsync();
            var ingredient = await CreateTestIngredientAsync("Cost Ingredient", "ING-COST", unitCost: 2m);

            await _recipeAppService.CreateAsync(new CreateRecipeDto
            {
                OutputProductVariantId = product.Id,
                PortionSize = 1,
                PortionUnit = "pcs",
                Items = new List<CreateRecipeItemDto>
                {
                    new() { IngredientDefinitionId = ingredient.Id, Quantity = 50, UnitCode = "g" }
                }
            });

            var cost = await GetProductCostAsync(product.Id, _currentOu.Id!.Value);
            cost.ShouldBeNull();
        });
    }

    #endregion

    #region Get / GetList

    [Fact]
    public async Task Should_Get_Recipe_By_Id_With_CrossModule_Details()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var product = await CreateTestProductAsync();
            var ingredient = await CreateTestIngredientAsync("Detail Ingredient", "ING-DET", unitCost: 1m);

            var created = await _recipeAppService.CreateAsync(new CreateRecipeDto
            {
                OutputProductVariantId = product.Id,
                PortionSize = 1,
                PortionUnit = "pcs",
                Items = new List<CreateRecipeItemDto>
                {
                    new() { IngredientDefinitionId = ingredient.Id, Quantity = 10, UnitCode = "g" }
                }
            });

            var fetched = await _recipeAppService.GetAsync(created.Id);

            fetched.OutputProductName.ShouldBe("Test Product"); // bkz. REST-203 - varsayılan varyantın Name'i null, gösterilen isim sahibi Product'ın adı
            fetched.Items.Single().IngredientName.ShouldBe(ingredient.Name);
            fetched.Items.Single().IngredientCode.ShouldBe(ingredient.Code);
        });
    }

    [Fact]
    public async Task Should_Throw_EntityNotFoundException_When_Recipe_Does_Not_Exist()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var exception = await Record.ExceptionAsync(async () =>
            {
                await _recipeAppService.GetAsync(Guid.NewGuid());
            });

            exception.ShouldNotBeNull();
            exception.ShouldBeAssignableTo<EntityNotFoundException>();
        });
    }

    [Fact]
    public async Task Should_Filter_List_By_ProductId()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var product1 = await CreateTestProductAsync("P1", "FLTP-001");
            var product2 = await CreateTestProductAsync("P2", "FLTP-002");
            var ingredient = await CreateTestIngredientAsync("Filter Ingredient", "ING-FLT", unitCost: 1m);

            var recipe1 = await _recipeAppService.CreateAsync(NewRecipe(product1.Id, ingredient.Id));
            await _recipeAppService.CreateAsync(NewRecipe(product2.Id, ingredient.Id));

            var result = await _recipeAppService.GetListAsync(new GetRecipeListDto { ProductVariantId = product1.Id });

            result.Items.ShouldContain(r => r.Id == recipe1.Id);
            result.Items.ShouldAllBe(r => r.OutputProductVariantId == product1.Id);
        });
    }

    [Fact]
    public async Task Should_Filter_List_By_IsActive()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var product = await CreateTestProductAsync();
            var ingredient = await CreateTestIngredientAsync("Active Filter Ingredient", "ING-ACTF", unitCost: 1m);

            var active = await _recipeAppService.CreateAsync(NewRecipe(product.Id, ingredient.Id));
            var toDeactivate = await CreateTestProductAsync("Deact Product", "DEACT-PRD");
            var inactive = await _recipeAppService.CreateAsync(NewRecipe(toDeactivate.Id, ingredient.Id));
            await _recipeAppService.DeactivateAsync(inactive.Id);

            var result = await _recipeAppService.GetListAsync(new GetRecipeListDto { IsActive = true });

            result.Items.ShouldContain(r => r.Id == active.Id);
            result.Items.ShouldNotContain(r => r.Id == inactive.Id);
        });
    }

    /// <summary>
    /// REST-75: GetListAsync artık her reçete için ayrı ayrı Product/IngredientDefinition/
    /// OrganizationUnit/ProductOrganizationUnit sorgusu atmıyor - sayfa başına sorgu sayısı
    /// reçete sayısından bağımsız (sabit) olmalı.
    /// </summary>
    [Fact]
    public async Task GetListAsync_Should_Use_Constant_Number_Of_Queries_Regardless_Of_Recipe_Count()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var ingredient = await CreateTestIngredientAsync("QCount Ingredient", "QCOUNT-ING", unitCost: 5m);

            var firstProduct = await CreateTestProductAsync("QCount Product 1", "QCOUNT-PRD-1");
            await _recipeAppService.CreateAsync(NewRecipe(firstProduct.Id, ingredient.Id));

            _queryCounter.Reset();
            await _recipeAppService.GetListAsync(new GetRecipeListDto { MaxResultCount = 100 });
            var queriesForOneRecipe = _queryCounter.Count;

            for (var i = 2; i <= 5; i++)
            {
                var product = await CreateTestProductAsync($"QCount Product {i}", $"QCOUNT-PRD-{i}");
                await _recipeAppService.CreateAsync(NewRecipe(product.Id, ingredient.Id));
            }

            _queryCounter.Reset();
            var fiveRecipesResult = await _recipeAppService.GetListAsync(new GetRecipeListDto { MaxResultCount = 100 });
            var queriesForFiveRecipes = _queryCounter.Count;

            fiveRecipesResult.Items.Count.ShouldBe(5);
            queriesForFiveRecipes.ShouldBe(queriesForOneRecipe);
        });
    }

    #endregion

    #region Update

    /// <summary>
    /// Madde 1: Reçete güncelleme de tıpkı oluşturma gibi artık Product.Cost'u otomatik
    /// hesaplamıyor/güncellemiyor - bkz. Should_Not_Update_Product_Cost_When_Creating_Recipe.
    /// </summary>
    [Fact]
    public async Task Should_Update_Recipe_Fields_Without_Touching_Product_Cost()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var product = await CreateTestProductAsync();
            var ingredient1 = await CreateTestIngredientAsync("Update Ingredient 1", "ING-UPD1", unitCost: 1m);
            var ingredient2 = await CreateTestIngredientAsync("Update Ingredient 2", "ING-UPD2", unitCost: 4m);

            var created = await _recipeAppService.CreateAsync(new CreateRecipeDto
            {
                OutputProductVariantId = product.Id,
                PortionSize = 1,
                PortionUnit = "pcs",
                Items = new List<CreateRecipeItemDto>
                {
                    new() { IngredientDefinitionId = ingredient1.Id, Quantity = 10, UnitCode = "g" }
                }
            });

            var updated = await _recipeAppService.UpdateAsync(created.Id, new UpdateRecipeDto
            {
                Name = "Renamed Recipe",
                PortionSize = 1,
                PortionUnit = "pcs",
                Items = new List<CreateRecipeItemDto>
                {
                    new() { IngredientDefinitionId = ingredient2.Id, Quantity = 25, UnitCode = "g" }
                },
                SubRecipes = new List<CreateRecipeSubRecipeDto>()
            });

            updated.Name.ShouldBe("Renamed Recipe");
            updated.Items.Single().IngredientDefinitionId.ShouldBe(ingredient2.Id);

            var cost = await GetProductCostAsync(product.Id, _currentOu.Id!.Value);
            cost.ShouldBeNull();

            var costDto = await _recipeAppService.CalculateCostAsync(updated.Id);
            costDto.TotalCost.ShouldBe(100m); // 25g * 4 TRY/g
        });
    }

    #endregion

    #region Delete / Activate / Deactivate

    [Fact]
    public async Task Should_Delete_Recipe()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var product = await CreateTestProductAsync();
            var ingredient = await CreateTestIngredientAsync("Delete Ingredient", "ING-DEL", unitCost: 1m);

            var created = await _recipeAppService.CreateAsync(NewRecipe(product.Id, ingredient.Id));

            await _recipeAppService.DeleteAsync(created.Id);

            var exists = await _recipeRepository.AnyAsync(r => r.Id == created.Id);
            exists.ShouldBeFalse();
        });
    }

    [Fact]
    public async Task Should_Activate_And_Deactivate_Recipe()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var product = await CreateTestProductAsync();
            var ingredient = await CreateTestIngredientAsync("Toggle Ingredient", "ING-TOG", unitCost: 1m);

            var created = await _recipeAppService.CreateAsync(NewRecipe(product.Id, ingredient.Id));

            var deactivated = await _recipeAppService.DeactivateAsync(created.Id);
            deactivated.IsActive.ShouldBeFalse();

            var reactivated = await _recipeAppService.ActivateAsync(created.Id);
            reactivated.IsActive.ShouldBeTrue();
        });
    }

    #endregion

    #region UpdateProductCostFromRecipeAsync

    [Fact]
    public async Task Should_Update_Product_Cost_From_Recipe_Endpoint()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var product = await CreateTestProductAsync();
            var ingredient = await CreateTestIngredientAsync("Sync Ingredient", "ING-SYNC", unitCost: 3m);

            var created = await _recipeAppService.CreateAsync(new CreateRecipeDto
            {
                OutputProductVariantId = product.Id,
                PortionSize = 1,
                PortionUnit = "pcs",
                Items = new List<CreateRecipeItemDto>
                {
                    new() { IngredientDefinitionId = ingredient.Id, Quantity = 10, UnitCode = "g" }
                },
                OrganizationUnitIds = new List<Guid>()
            });

            // Tenant geneli reçete: stoku uygun olan HER şubede ayrı hesaplanır - burada tek
            // şube (constructor'daki varsayılan test şubesi) stoklu olduğu için sadece o
            // şubenin ProductOrganizationUnit.Cost'u güncellenir.
            await _recipeAppService.UpdateProductCostFromRecipeAsync(created.Id);

            var cost = await GetProductCostAsync(product.Id, _currentOu.Id!.Value);
            cost.ShouldBe(30m); // 10g * 3 TRY/g
        });
    }

    #endregion

    #region Bilinen hatalar (RED - şu anki kodda başarısız olması beklenir)

    /// <summary>
    /// bkz. REST-174: UpdateRecipeDto.SubRecipes nullable, ama RecipeAppService.UpdateAsync
    /// artık `input.SubRecipes ?? new List&lt;CreateRecipeSubRecipeDto&gt;()` ile null'a karşı
    /// açıkça korunuyor - eski JSON-tabanlı implementasyonun null-crash hatası (bkz. git geçmişi)
    /// artık yapısal olarak imkansız.
    /// </summary>
    [Fact]
    public async Task Should_Not_Throw_When_Updating_Recipe_With_Null_SubRecipes()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var product = await CreateTestProductAsync();
            var ingredient = await CreateTestIngredientAsync("Null Subrecipe Ingredient", "ING-NULLSUB", unitCost: 1m);

            var created = await _recipeAppService.CreateAsync(NewRecipe(product.Id, ingredient.Id));

            var exception = await Record.ExceptionAsync(async () =>
            {
                await _recipeAppService.UpdateAsync(created.Id, new UpdateRecipeDto
                {
                    Name = "No Subrecipes Sent",
                    PortionSize = 1,
                    PortionUnit = "pcs",
                    Items = new List<CreateRecipeItemDto>
                    {
                        new() { IngredientDefinitionId = ingredient.Id, Quantity = 10, UnitCode = "g" }
                    },
                    SubRecipes = null
                });
            });

            exception.ShouldBeNull();
        });
    }

    /// <summary>
    /// Madde 3: DeleteAsync artık şubeye özel reçetenin kendi şubesindeki
    /// ProductOrganizationUnit.Cost'unu temizliyor.
    /// </summary>
    [Fact]
    public async Task Should_Reset_Product_Cost_When_Branch_Specific_Recipe_Is_Deleted()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var product = await CreateTestProductAsync();
            var ingredient = await CreateTestIngredientAsync("Stale Cost Ingredient", "ING-STALE", unitCost: 5m);

            var created = await _recipeAppService.CreateAsync(new CreateRecipeDto
            {
                OutputProductVariantId = product.Id,
                PortionSize = 1,
                PortionUnit = "pcs",
                Items = new List<CreateRecipeItemDto>
                {
                    new() { IngredientDefinitionId = ingredient.Id, Quantity = 10, UnitCode = "g" }
                }
            });

            await _recipeAppService.UpdateProductCostFromRecipeAsync(created.Id);
            (await GetProductCostAsync(product.Id, _currentOu.Id!.Value)).ShouldBe(50m); // 10g * 5 TRY/g

            await _recipeAppService.DeleteAsync(created.Id);

            var cost = await GetProductCostAsync(product.Id, _currentOu.Id!.Value);
            cost.ShouldBeNull();
        });
    }

    #endregion

    #region Çapraz-şube reçete/stok senaryosu (regresyon)

    /// <summary>
    /// Kök sorun: Recipe tenant geneli (OU filtresiz), ama RecipeItem.IngredientDefinitionId eskiden
    /// doğrudan şubeye özel bir Ingredient.Id'ye işaret ediyordu. Product çok şubeli hale
    /// gelince (bkz. ProductOrganizationUnit), aynı ürün/reçete başka bir şubeden açılabilir
    /// olacak ve bu, Ingredient'ın ambient OU filtresiyle çözülemediği durumlarda
    /// KeyNotFoundException/InvalidOperationException'a yol açıyordu.
    ///
    /// Çözüm: RecipeItem.IngredientDefinitionId artık tenant geneli IngredientDefinition'ı işaret ediyor
    /// (her zaman çözülür, şube bağlamından bağımsız); sadece MALİYET hesaplaması o anki OU'nun
    /// stok kaydını arıyor ve bulunamazsa ham exception yerine anlamlı bir BusinessException
    /// fırlatıyor.
    /// </summary>
    [Fact]
    public async Task Should_Resolve_Recipe_Details_From_Other_Branch_But_Give_Clear_Error_When_Not_Stocked_There()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            using (_dataFilter.Enable<IMultiOrganizationUnit>())
            {
                var ou1 = Guid.NewGuid();
                var ou2 = Guid.NewGuid();

                _currentOu.Change(ou1);
                var product = await CreateTestProductAsync();
                var definition = await CreateTestIngredientAsync("Cross Branch Ingredient", "ING-XBR", unitCost: 4m);
                // CreateTestIngredientAsync stok kaydını current OU (ou1) altında oluşturur.

                var recipe = await _recipeAppService.CreateAsync(new CreateRecipeDto
                {
                    OutputProductVariantId = product.Id,
                    PortionSize = 1,
                    PortionUnit = "pcs",
                    Items = new List<CreateRecipeItemDto>
                    {
                        new() { IngredientDefinitionId = definition.Id, Quantity = 10, UnitCode = "g" }
                    },
                    OrganizationUnitIds = new List<Guid>()
                });

                // Şube 2 bağlamına geç - burada bu ingredient hiç stoklanmıyor.
                _currentOu.Change(ou2);

                // Reçete/ürün bilgisi hâlâ görünür ve isim/kod tenant geneli tanımdan çözülür
                // (eskiden bu noktada KeyNotFoundException fırlardı).
                var fetched = await _recipeAppService.GetAsync(recipe.Id);
                fetched.Items.Single().IngredientName.ShouldBe("Cross Branch Ingredient");

                // Maliyet hesaplama ise OU2'de stok olmadığı için anlamlı bir hata vermeli
                // (eskiden InvalidOperationException: "Sequence contains no matching element").
                var exception = await Assert.ThrowsAsync<BusinessException>(async () =>
                {
                    await _recipeAppService.CalculateCostAsync(recipe.Id);
                });
                exception.Code.ShouldBe("Recipe:IngredientNotStockedInCurrentBranch");

                // OU2'de de stok açılınca maliyet doğru şekilde OU2'nin verisiyle hesaplanmalı.
                var ou2Stock = new Ingredient(Guid.NewGuid(), definition.Id, unitCost: 9m, currency: "TRY");
                ou2Stock.OrganizationUnitId = ou2;
                await _ingredientRepository.InsertAsync(ou2Stock, autoSave: true);

                var costDto = await _recipeAppService.CalculateCostAsync(recipe.Id);
                costDto.TotalCost.ShouldBe(90m); // 10g * 9 TRY/g (OU2 maliyeti, OU1'in 4 TRY'si değil)
            }
        });
    }

    #endregion

    #region Şubeye özel reçete (Faz C)

    [Fact]
    public async Task Should_Create_Branch_Specific_Recipe_And_Not_Affect_Product_Cost()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var branch = await CreateTestOrganizationUnitAsync();
            var product = await CreateTestProductAsync();

            // Maliyet artık reçetenin kendi şubesinden (ambient'ten değil) açıkça okunuyor - stok
            // bu yüzden branch.Id'ye geçildikten SONRA oluşturulmalı.
            _currentOu.Change(branch.Id);
            var ingredient = await CreateTestIngredientAsync("Branch Recipe Ingredient", "ING-BRANCH", unitCost: 5m);

            var dto = await _recipeAppService.CreateAsync(new CreateRecipeDto
            {
                OutputProductVariantId = product.Id,
                PortionSize = 1,
                PortionUnit = "pcs",
                Items = new List<CreateRecipeItemDto>
                {
                    new() { IngredientDefinitionId = ingredient.Id, Quantity = 10, UnitCode = "g" }
                }
            });

            dto.OrganizationUnitIds.ShouldBe(new List<Guid> { branch.Id });

            // Reçete oluşturma hâlâ maliyet hesaplamıyor/yazmıyor (bkz. Madde 1).
            var cost = await GetProductCostAsync(product.Id, branch.Id);
            cost.ShouldBeNull();

            // Ama kendi maliyeti CalculateCostAsync ile doğru hesaplanabilmeli.
            var costDto = await _recipeAppService.CalculateCostAsync(dto.Id);
            costDto.TotalCost.ShouldBe(50m); // 10g * 5 TRY/g
        });
    }

    [Fact]
    public async Task Should_Throw_When_Creating_Second_Active_TenantWide_Recipe_For_Same_Product()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var product = await CreateTestProductAsync();
            var ingredient = await CreateTestIngredientAsync("Dup Scope Ingredient", "ING-DUPSCOPE", unitCost: 1m);

            await _recipeAppService.CreateAsync(NewRecipe(product.Id, ingredient.Id, applyToAllOrganizationUnits: true));

            var exception = await Assert.ThrowsAsync<BusinessException>(async () =>
            {
                await _recipeAppService.CreateAsync(NewRecipe(product.Id, ingredient.Id, applyToAllOrganizationUnits: true));
            });

            exception.Code.ShouldBe("Recipe:DuplicateActiveRecipeForScope");
        });
    }

    [Fact]
    public async Task Should_Allow_TenantWide_And_BranchSpecific_Recipe_To_Coexist_For_Same_Product()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var branch = await CreateTestOrganizationUnitAsync();
            var product = await CreateTestProductAsync();
            var ingredient = await CreateTestIngredientAsync("Coexist Ingredient", "ING-COEXIST", unitCost: 1m);

            var tenantWide = await _recipeAppService.CreateAsync(
                NewRecipe(product.Id, ingredient.Id, applyToAllOrganizationUnits: true));

            _currentOu.Change(branch.Id);

            var branchSpecific = await _recipeAppService.CreateAsync(new CreateRecipeDto
            {
                OutputProductVariantId = product.Id,
                PortionSize = 1,
                PortionUnit = "pcs",
                Items = new List<CreateRecipeItemDto>
                {
                    new() { IngredientDefinitionId = ingredient.Id, Quantity = 10, UnitCode = "g" }
                }
            });

            tenantWide.OrganizationUnitIds.ShouldBeEmpty();
            branchSpecific.OrganizationUnitIds.ShouldBe(new List<Guid> { branch.Id });
        });
    }

    [Fact]
    public async Task Should_Filter_List_By_OrganizationUnit_Returning_TenantWide_And_Own_Branch_Recipes()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var branch1 = await CreateTestOrganizationUnitAsync();
            var branch2 = await CreateTestOrganizationUnitAsync();
            var product = await CreateTestProductAsync();
            var ingredient = await CreateTestIngredientAsync("Scope Filter Ingredient", "ING-SCOPEFLT", unitCost: 1m);

            var tenantWide = await _recipeAppService.CreateAsync(
                NewRecipe(product.Id, ingredient.Id, applyToAllOrganizationUnits: true));

            var branch1Product = await CreateTestProductAsync("Branch1 Product", "BR1-PRD");

            _currentOu.Change(branch1.Id);

            var branch1Recipe = await _recipeAppService.CreateAsync(new CreateRecipeDto
            {
                OutputProductVariantId = branch1Product.Id,
                PortionSize = 1,
                PortionUnit = "pcs",
                Items = new List<CreateRecipeItemDto>
                {
                    new() { IngredientDefinitionId = ingredient.Id, Quantity = 10, UnitCode = "g" }
                }
            });

            var result = await _recipeAppService.GetListAsync(new GetRecipeListDto { OrganizationUnitId = branch2.Id });

            result.Items.ShouldContain(r => r.Id == tenantWide.Id);
            result.Items.ShouldNotContain(r => r.Id == branch1Recipe.Id);
        });
    }

    [Fact]
    public async Task Should_Default_List_To_Current_OrganizationUnit_When_No_OrganizationUnit_Filter_Is_Provided()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var branch1 = await CreateTestOrganizationUnitAsync("Default Scope Branch 1");
            var branch2 = await CreateTestOrganizationUnitAsync("Default Scope Branch 2");
            var ingredient = await CreateTestIngredientAsync("Default Scope Ingredient", "ING-DEFAULT-SCOPE", unitCost: 1m);

            var tenantWideProduct = await CreateTestProductAsync("Tenant Wide Scope Product", "TWSCOPE-PRD");
            var tenantWideRecipe = await _recipeAppService.CreateAsync(
                NewRecipe(tenantWideProduct.Id, ingredient.Id, applyToAllOrganizationUnits: true));

            _currentOu.Change(branch1.Id);
            var branch1Product = await CreateTestProductAsync("Default Scope Product 1", "DFSCOPE-PRD-1");
            var branch1Recipe = await _recipeAppService.CreateAsync(NewRecipe(branch1Product.Id, ingredient.Id));

            _currentOu.Change(branch2.Id);
            var branch2Product = await CreateTestProductAsync("Default Scope Product 2", "DFSCOPE-PRD-2");
            var branch2Recipe = await _recipeAppService.CreateAsync(NewRecipe(branch2Product.Id, ingredient.Id));

            _currentOu.Change(branch1.Id);
            var result = await _recipeAppService.GetListAsync(new GetRecipeListDto());

            result.Items.ShouldContain(r => r.Id == tenantWideRecipe.Id);
            result.Items.ShouldContain(r => r.Id == branch1Recipe.Id);
            result.Items.ShouldNotContain(r => r.Id == branch2Recipe.Id);
        });
    }

    [Fact]
    public async Task Should_Return_Selected_Branch_Cost_For_TenantWide_Recipe_In_List()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var branch1 = await CreateTestOrganizationUnitAsync("Cost Branch 1");
            var branch2 = await CreateTestOrganizationUnitAsync("Cost Branch 2");
            var productVariant = await CreateTestProductAsync("Tenant Wide Cost Product", "TWCOST-PRD");
            var ingredient = await CreateTestIngredientAsync("Tenant Wide Cost Ingredient", "ING-TWCOST", unitCost: 1m);

            var recipe = await _recipeAppService.CreateAsync(
                NewRecipe(productVariant.Id, ingredient.Id, applyToAllOrganizationUnits: true));

            var branch1Link = new ProductOrganizationUnit(Guid.NewGuid(), productVariant.Id, branch1.Id);
            branch1Link.UpdateCost(125m, "TRY", recipe.Id, recipe.CurrentVersionNumber);
            await _productOrganizationUnitRepository.InsertAsync(branch1Link, autoSave: true);

            var branch2Link = new ProductOrganizationUnit(Guid.NewGuid(), productVariant.Id, branch2.Id);
            branch2Link.UpdateCost(275m, "EUR", recipe.Id, recipe.CurrentVersionNumber);
            await _productOrganizationUnitRepository.InsertAsync(branch2Link, autoSave: true);

            _currentOu.Change(branch1.Id);

            var result = await _recipeAppService.GetListAsync(new GetRecipeListDto
            {
                OrganizationUnitId = branch2.Id
            });

            var listedRecipe = result.Items.Single(r => r.Id == recipe.Id);
            listedRecipe.CostPerPortion.ShouldBe(275m);
            listedRecipe.Currency.ShouldBe("EUR");
        });
    }

    /// <summary>
    /// Bir reçete birden fazla (ama tümü değil) belirli şubeye açıkça atanabilmeli: yalnızca o
    /// şubelerde listelenmeli/geçerli olmalı, diğer şubelerde görünmemeli; maliyet senkronizasyonu
    /// da yalnızca atandığı şubelere yazılmalı.
    /// </summary>
    [Fact]
    public async Task Should_Assign_Recipe_To_Multiple_Specific_Branches()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var branch1 = await CreateTestOrganizationUnitAsync();
            var branch2 = await CreateTestOrganizationUnitAsync();
            var branch3 = await CreateTestOrganizationUnitAsync();
            var product = await CreateTestProductAsync();

            // Aynı tanım (IngredientDefinition) iki şubede de stoklu olsun - RecipeItem tek bir
            // tanıma işaret eder, maliyet ise her şubenin kendi Ingredient (stok) kaydından gelir.
            _currentOu.Change(branch1.Id);
            var definition = await CreateTestIngredientAsync("Multi Branch Ingredient", "ING-MB", unitCost: 2m);

            var branch3Stock = new Ingredient(Guid.NewGuid(), definition.Id, unitCost: 2m, currency: "TRY");
            branch3Stock.OrganizationUnitId = branch3.Id;
            await _ingredientRepository.InsertAsync(branch3Stock, autoSave: true);

            var multiBranchRecipe = await _recipeAppService.CreateAsync(new CreateRecipeDto
            {
                OutputProductVariantId = product.Id,
                PortionSize = 1,
                PortionUnit = "pcs",
                Items = new List<CreateRecipeItemDto>
                {
                    new() { IngredientDefinitionId = definition.Id, Quantity = 10, UnitCode = "g" }
                },
                OrganizationUnitIds = new List<Guid> { branch1.Id, branch3.Id }
            });

            multiBranchRecipe.OrganizationUnitIds.ShouldBe(new List<Guid> { branch1.Id, branch3.Id }, ignoreOrder: true);

            // Listeleme: yalnızca atandığı şubelerde görünmeli.
            var branch1List = await _recipeAppService.GetListAsync(new GetRecipeListDto { OrganizationUnitId = branch1.Id });
            branch1List.Items.ShouldContain(r => r.Id == multiBranchRecipe.Id);

            var branch3List = await _recipeAppService.GetListAsync(new GetRecipeListDto { OrganizationUnitId = branch3.Id });
            branch3List.Items.ShouldContain(r => r.Id == multiBranchRecipe.Id);

            var branch2List = await _recipeAppService.GetListAsync(new GetRecipeListDto { OrganizationUnitId = branch2.Id });
            branch2List.Items.ShouldNotContain(r => r.Id == multiBranchRecipe.Id);

            // Maliyet senkronizasyonu yalnızca atandığı iki şubeye yazılmalı, branch2'ye değil.
            await _recipeAppService.UpdateProductCostFromRecipeAsync(multiBranchRecipe.Id);

            (await GetProductCostAsync(product.Id, branch1.Id)).ShouldBe(20m); // 10g * 2 TRY/g
            (await GetProductCostAsync(product.Id, branch3.Id)).ShouldBe(20m);
            (await GetProductCostAsync(product.Id, branch2.Id)).ShouldBeNull();

            // branch2 hâlâ boşta - aynı ürün için branch2'ye özel yeni bir reçete çakışmamalı.
            _currentOu.Change(branch2.Id);
            var branch2Recipe = await _recipeAppService.CreateAsync(new CreateRecipeDto
            {
                OutputProductVariantId = product.Id,
                PortionSize = 1,
                PortionUnit = "pcs",
                Items = new List<CreateRecipeItemDto>
                {
                    new() { IngredientDefinitionId = definition.Id, Quantity = 5, UnitCode = "g" }
                }
            });
            branch2Recipe.OrganizationUnitIds.ShouldBe(new List<Guid> { branch2.Id });

            // Ama branch1 ile örtüşen bir çoklu-şube reçetesi (branch1 + branch2) çakışmalı.
            var exception = await Assert.ThrowsAsync<BusinessException>(async () =>
            {
                await _recipeAppService.CreateAsync(new CreateRecipeDto
                {
                    OutputProductVariantId = product.Id,
                    PortionSize = 1,
                    PortionUnit = "pcs",
                    Items = new List<CreateRecipeItemDto>
                    {
                        new() { IngredientDefinitionId = definition.Id, Quantity = 5, UnitCode = "g" }
                    },
                    OrganizationUnitIds = new List<Guid> { branch1.Id, branch2.Id }
                });
            });
            exception.Code.ShouldBe("Recipe:DuplicateActiveRecipeForScope");
        });
    }

    /// <summary>
    /// Madde 3: Maliyet artık şubeye özel (ProductOrganizationUnit) olduğundan, şubeye özel bir
    /// reçetenin maliyetini kendi şubesine senkronize etmek artık güvenli - eskiden tek bir
    /// paylaşılan Product.Cost'u yanlışlıkla ezme riski vardı, o risk artık yok.
    /// </summary>
    [Fact]
    public async Task Should_Sync_BranchSpecific_Recipe_Cost_To_Its_Own_Branch_Only()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var branch = await CreateTestOrganizationUnitAsync();
            var otherBranch = await CreateTestOrganizationUnitAsync();
            var product = await CreateTestProductAsync();

            // Maliyet artık reçetenin kendi şubesinden (ambient'ten değil) açıkça okunuyor - stok
            // bu yüzden branch.Id'ye geçildikten SONRA oluşturulmalı.
            _currentOu.Change(branch.Id);
            var ingredient = await CreateTestIngredientAsync("Sync Guard Ingredient", "ING-SYNCGUARD", unitCost: 1m);

            var recipe = await _recipeAppService.CreateAsync(new CreateRecipeDto
            {
                OutputProductVariantId = product.Id,
                PortionSize = 1,
                PortionUnit = "pcs",
                Items = new List<CreateRecipeItemDto>
                {
                    new() { IngredientDefinitionId = ingredient.Id, Quantity = 10, UnitCode = "g" }
                }
            });

            await _recipeAppService.UpdateProductCostFromRecipeAsync(recipe.Id);

            (await GetProductCostAsync(product.Id, branch.Id)).ShouldBe(10m); // 10g * 1 TRY/g
            // Diğer şubede bu ingredient hiç stoklanmadığı için etkilenmemeli.
            (await GetProductCostAsync(product.Id, otherBranch.Id)).ShouldBeNull();
        });
    }

    #endregion

    #region Alt reçeteler (REST-174)

    /// <summary>
    /// İki seviyeli reçete: "Pizza" -> phantom alt reçete "Sos" (100g domates) + kendi malzemesi
    /// (200g hamur). Sos'un porsiyon maliyeti (100g domates = 500 TRY, PortionSize=100 -> 500
    /// TRY/porsiyon) × kullanılan porsiyon oranı (50/100=0.5) = 250 TRY katkı; + hamur 200g*2=400
    /// TRY = TOPLAM 650 TRY.
    /// </summary>
    [Fact]
    public async Task Should_Calculate_Cost_Recursively_For_Phantom_SubRecipe()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var sauceProduct = await CreateTestProductAsync("Sauce Product", "PRD-SAUCE");
            var tomato = await CreateTestIngredientAsync("Tomato", "ING-TOMATO", unitCost: 5m);

            var sauceRecipe = await _recipeAppService.CreateAsync(new CreateRecipeDto
            {
                OutputProductVariantId = sauceProduct.Id,
                PortionSize = 100,
                PortionUnit = "g",
                Items = new List<CreateRecipeItemDto>
                {
                    new() { IngredientDefinitionId = tomato.Id, Quantity = 100, UnitCode = "g" } // 100g * 5 TRY/g = 500 TRY / 100g porsiyon
                }
            });

            var pizzaProduct = await CreateTestProductAsync("Pizza Product", "PRD-PIZZA");
            var dough = await CreateTestIngredientAsync("Dough", "ING-DOUGH", unitCost: 2m);

            var pizzaRecipe = await _recipeAppService.CreateAsync(new CreateRecipeDto
            {
                OutputProductVariantId = pizzaProduct.Id,
                PortionSize = 1,
                PortionUnit = "pcs",
                Items = new List<CreateRecipeItemDto>
                {
                    new() { IngredientDefinitionId = dough.Id, Quantity = 200, UnitCode = "g" } // 200g * 2 TRY/g = 400 TRY
                },
                SubRecipes = new List<CreateRecipeSubRecipeDto>
                {
                    new() { SubRecipeId = sauceRecipe.Id, Quantity = 50 } // sauceRecipe'nin PortionUnit'i (g) cinsinden 50g
                }
            });

            var costDto = await _recipeAppService.CalculateCostAsync(pizzaRecipe.Id);

            costDto.ItemCosts.Single().TotalCost.ShouldBe(400m);
            costDto.SubRecipeCosts.Single().TotalCost.ShouldBe(250m);
            costDto.SubRecipeCosts.Single().IsStockTracked.ShouldBeFalse();
            costDto.TotalCost.ShouldBe(650m);
        });
    }

    /// <summary>
    /// Stoklanan alt reçete maliyeti, alt reçetenin KENDİ Items'ından DEĞİL, ara ürünün stok
    /// kartındaki (Ingredient.UnitCost) güncel maliyetten gelir - tıpkı normal bir RecipeItem gibi.
    /// </summary>
    [Fact]
    public async Task Should_Calculate_Cost_For_StockTracked_SubRecipe_From_Ingredient_UnitCost()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            // Ara ürünün kendi stok kartı - maliyeti REST-175 (üretim emri, henüz yok) yerine burada
            // doğrudan elle set ediliyor, tıpkı canlıda manuel bir düzeltme/alışla dolacağı gibi.
            var sauceIntermediate = await CreateTestIngredientAsync("Stocked Sauce", "ING-STOCKSAUCE", unitCost: 8m);

            // bkz. REST-202: sauceRecipe'nin çıktısı SADECE ara ürün - OutputProductVariantId BİLEREK
            // verilmiyor (bir reçete aynı anda hem Product hem IngredientDefinition çıktısına sahip olamaz).
            var sauceRecipe = await _recipeAppService.CreateAsync(new CreateRecipeDto
            {
                PortionSize = 100,
                PortionUnit = "g",
                Items = new List<CreateRecipeItemDto>
                {
                    new() { IngredientDefinitionId = sauceIntermediate.Id, Quantity = 1, UnitCode = "g" } // Items zorunlu (MinLength(1)) - maliyete katkısı önemsiz
                },
                // bkz. REST-175: bir alt reçetenin IsStockTracked=true olarak referans verilebilmesi
                // için önce KENDİSİNİN bir üretim çıktısı (OutputIngredientDefinitionId) tanımlaması gerekiyor.
                OutputIngredientDefinitionId = sauceIntermediate.Id
            });

            var pizzaProduct = await CreateTestProductAsync("Pizza With Stocked Sauce", "PRD-PIZZA-STOCKED");
            var dough = await CreateTestIngredientAsync("Dough2", "ING-DOUGH2", unitCost: 1m);

            var pizzaRecipe = await _recipeAppService.CreateAsync(new CreateRecipeDto
            {
                OutputProductVariantId = pizzaProduct.Id,
                PortionSize = 1,
                PortionUnit = "pcs",
                Items = new List<CreateRecipeItemDto>
                {
                    new() { IngredientDefinitionId = dough.Id, Quantity = 100, UnitCode = "g" } // 100 TRY
                },
                SubRecipes = new List<CreateRecipeSubRecipeDto>
                {
                    new()
                    {
                        SubRecipeId = sauceRecipe.Id,
                        Quantity = 50
                    } // 50g * 8 TRY/g = 400 TRY (ara ürünün KENDİ stok maliyetinden - sauceRecipe'nin Items'ından DEĞİL; sauceRecipe.OutputIngredientDefinitionId'den türetilir - bkz. REST-202)
                }
            });

            var costDto = await _recipeAppService.CalculateCostAsync(pizzaRecipe.Id);

            costDto.SubRecipeCosts.Single().IsStockTracked.ShouldBeTrue();
            costDto.SubRecipeCosts.Single().TotalCost.ShouldBe(400m);
            costDto.TotalCost.ShouldBe(500m); // 100 (hamur) + 400 (stoklanan sos)
        });
    }

    /// <summary>Doğrudan (A -> A) VE dolaylı (A -> B -> A) dairesel referans reddedilmeli.</summary>
    [Fact]
    public async Task Should_Reject_Circular_SubRecipe_Reference()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var productA = await CreateTestProductAsync("Recipe A", "PRD-CIRC-A");
            var productB = await CreateTestProductAsync("Recipe B", "PRD-CIRC-B");
            var ingredient = await CreateTestIngredientAsync("Circular Ingredient", "ING-CIRC", unitCost: 1m);

            var recipeA = await _recipeAppService.CreateAsync(new CreateRecipeDto
            {
                OutputProductVariantId = productA.Id,
                PortionSize = 1,
                PortionUnit = "pcs",
                Items = new List<CreateRecipeItemDto> { new() { IngredientDefinitionId = ingredient.Id, Quantity = 1, UnitCode = "g" } }
            });

            var recipeB = await _recipeAppService.CreateAsync(new CreateRecipeDto
            {
                OutputProductVariantId = productB.Id,
                PortionSize = 1,
                PortionUnit = "pcs",
                Items = new List<CreateRecipeItemDto> { new() { IngredientDefinitionId = ingredient.Id, Quantity = 1, UnitCode = "g" } },
                SubRecipes = new List<CreateRecipeSubRecipeDto> { new() { SubRecipeId = recipeA.Id, Quantity = 1 } }
            });

            // A -> B -> A (dolaylı döngü) - A'yı B'ye referans verecek şekilde güncellemeye çalış.
            var exception = await Assert.ThrowsAsync<BusinessException>(async () =>
            {
                await _recipeAppService.UpdateAsync(recipeA.Id, new UpdateRecipeDto
                {
                    PortionSize = 1,
                    PortionUnit = "pcs",
                    Items = new List<CreateRecipeItemDto> { new() { IngredientDefinitionId = ingredient.Id, Quantity = 1, UnitCode = "g" } },
                    SubRecipes = new List<CreateRecipeSubRecipeDto> { new() { SubRecipeId = recipeB.Id, Quantity = 1 } }
                });
            });

            exception.Code.ShouldBe("Recipe:CircularSubRecipeReference");
        });
    }

    /// <summary>bkz. REST-174 madde 2: artık gerçek bir FK var - alt reçete olarak kullanılan bir reçete silinemez.</summary>
    [Fact]
    public async Task Should_Reject_Deleting_Recipe_Used_As_SubRecipe()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var subProduct = await CreateTestProductAsync("Sub Product For Delete Guard", "PRD-DELGUARD-SUB");
            var parentProduct = await CreateTestProductAsync("Parent Product For Delete Guard", "PRD-DELGUARD-PARENT");
            var ingredient = await CreateTestIngredientAsync("Delete Guard Ingredient", "ING-DELGUARD", unitCost: 1m);

            var subRecipe = await _recipeAppService.CreateAsync(new CreateRecipeDto
            {
                OutputProductVariantId = subProduct.Id,
                PortionSize = 1,
                PortionUnit = "pcs",
                Items = new List<CreateRecipeItemDto> { new() { IngredientDefinitionId = ingredient.Id, Quantity = 1, UnitCode = "g" } }
            });

            await _recipeAppService.CreateAsync(new CreateRecipeDto
            {
                OutputProductVariantId = parentProduct.Id,
                PortionSize = 1,
                PortionUnit = "pcs",
                Items = new List<CreateRecipeItemDto> { new() { IngredientDefinitionId = ingredient.Id, Quantity = 1, UnitCode = "g" } },
                SubRecipes = new List<CreateRecipeSubRecipeDto> { new() { SubRecipeId = subRecipe.Id, Quantity = 1 } }
            });

            var exception = await Assert.ThrowsAsync<BusinessException>(async () =>
            {
                await _recipeAppService.DeleteAsync(subRecipe.Id);
            });

            exception.Code.ShouldBe("Recipe:RecipeUsedAsSubRecipe");
        });
    }

    #endregion

    #region OutputIngredientDefinitionId (REST-175)

    [Fact]
    public async Task Should_Set_OutputIngredientDefinitionId_When_Unit_Compatible()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var ingredient = await CreateTestIngredientAsync("Output Ingredient", "ING-OUTPUT", unitCost: 1m);
            var output = await CreateTestIngredientAsync("Sauce Output", "ING-SAUCEOUT", unitCost: 1m);

            // bkz. REST-202: bu reçetenin çıktısı SADECE ara ürün - OutputProductVariantId BİLEREK verilmiyor.
            var dto = await _recipeAppService.CreateAsync(new CreateRecipeDto
            {
                Name = "Output Recipe",
                PortionSize = 1,
                PortionUnit = "g", // output tanımının BaseUnit'i ile (bkz. CreateTestIngredientAsync) aynı - uyumlu.
                Items = new List<CreateRecipeItemDto> { new() { IngredientDefinitionId = ingredient.Id, Quantity = 1, UnitCode = "g" } },
                OutputIngredientDefinitionId = output.Id
            });

            dto.OutputIngredientDefinitionId.ShouldBe(output.Id);
            dto.OutputIngredientDefinitionName.ShouldBe("Sauce Output");
        });
    }

    [Fact]
    public async Task Should_Reject_OutputIngredientDefinitionId_When_PortionUnit_Incompatible()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var product = await CreateTestProductAsync("Incompatible Output Product", "PRD-INCOMPAT");
            var ingredient = await CreateTestIngredientAsync("Incompat Ingredient", "ING-INCOMPAT", unitCost: 1m);
            var output = await CreateTestIngredientAsync("Incompat Output", "ING-INCOMPATOUT", unitCost: 1m);

            var exception = await Assert.ThrowsAsync<BusinessException>(async () =>
            {
                await _recipeAppService.CreateAsync(new CreateRecipeDto
                {
                    OutputProductVariantId = product.Id,
                    PortionSize = 1,
                    PortionUnit = "pcs", // output tanımının BaseUnit'i "g" - "pcs" için hiçbir dönüşüm tanımlı değil.
                    Items = new List<CreateRecipeItemDto> { new() { IngredientDefinitionId = ingredient.Id, Quantity = 1, UnitCode = "g" } },
                    OutputIngredientDefinitionId = output.Id
                });
            });

            exception.Code.ShouldBe("Recipe:OutputUnitIncompatible");
        });
    }

    // bkz. REST-202: alt reçetenin stoklanan/phantom ayrımı artık girdi olarak alınmıyor,
    // referans verilen reçetenin KENDİ OutputIngredientDefinitionId'sinden türetiliyor - bu
    // yüzden eski "IngredientDefinitionId eşleşmiyor" tutarsızlığı yapısal olarak imkansız hale
    // geldi (eski Should_Reject_StockTracked_SubRecipe_When_* testleri bu nedenle kaldırıldı).

    /// <summary>bkz. REST-202: bir reçetenin çıktısı en fazla bir türden olabilir.</summary>
    [Fact]
    public async Task Should_Reject_Creating_Recipe_With_Both_OutputProductId_And_OutputIngredientDefinitionId()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var product = await CreateTestProductAsync("Both Outputs Product", "PRD-BOTHOUT");
            var ingredient = await CreateTestIngredientAsync("Both Outputs Ingredient", "ING-BOTHOUT", unitCost: 1m);
            var output = await CreateTestIngredientAsync("Both Outputs Output", "ING-BOTHOUT-OUT", unitCost: 1m);

            var exception = await Assert.ThrowsAsync<BusinessException>(async () =>
            {
                await _recipeAppService.CreateAsync(new CreateRecipeDto
                {
                    OutputProductVariantId = product.Id,
                    PortionSize = 1,
                    PortionUnit = "g", // output tanımıyla uyumlu - bu testte OutputUnitIncompatible'a takılmasın diye.
                    Items = new List<CreateRecipeItemDto> { new() { IngredientDefinitionId = ingredient.Id, Quantity = 1, UnitCode = "g" } },
                    OutputIngredientDefinitionId = output.Id
                });
            });

            exception.Code.ShouldBe("Recipe:RecipeCannotHaveBothOutputs");
        });
    }

    /// <summary>
    /// bkz. REST-202: ara ürün için artık sahte bir Product açmaya gerek yok - bu, bu ticket'ın
    /// çözdüğü asıl UX sorunu (bkz. "ürünü neden açıyorum?" tartışması).
    /// </summary>
    [Fact]
    public async Task Should_Create_Intermediate_Only_Recipe_Without_Any_Product()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var ingredient = await CreateTestIngredientAsync("Intermediate Only Ingredient", "ING-INTONLY", unitCost: 1m);
            var output = await CreateTestIngredientAsync("Intermediate Only Output", "ING-INTONLY-OUT", unitCost: 1m);

            var dto = await _recipeAppService.CreateAsync(new CreateRecipeDto
            {
                Name = "Homemade Sauce",
                PortionSize = 1,
                PortionUnit = "g",
                Items = new List<CreateRecipeItemDto> { new() { IngredientDefinitionId = ingredient.Id, Quantity = 1, UnitCode = "g" } },
                OutputIngredientDefinitionId = output.Id
            });

            dto.OutputProductVariantId.ShouldBeNull();
            dto.OutputProductName.ShouldBeNull();
            dto.OutputIngredientDefinitionId.ShouldBe(output.Id);
        });
    }

    #endregion

    #region Helpers

    private static readonly System.Reflection.PropertyInfo OuCodePropertyInfo =
        typeof(OrganizationUnit).GetProperty(nameof(OrganizationUnit.Code))!;

    private int _nextOuCode = 1;

    private async Task<OrganizationUnit> CreateTestOrganizationUnitAsync(string displayName = "Test Branch")
    {
        var ou = new OrganizationUnit(Guid.NewGuid(), displayName);
        OuCodePropertyInfo.SetValue(ou, (_nextOuCode++).ToString());
        return await _organizationUnitRepository.InsertAsync(ou, autoSave: true);
    }

    private static CreateRecipeDto NewRecipe(
        Guid productId,
        Guid ingredientId,
        decimal quantity = 10,
        bool applyToAllOrganizationUnits = false)
    {
        return new CreateRecipeDto
        {
            OutputProductVariantId = productId,
            PortionSize = 1,
            PortionUnit = "pcs",
            Items = new List<CreateRecipeItemDto>
            {
                new() { IngredientDefinitionId = ingredientId, Quantity = quantity, UnitCode = "g" }
            },
            OrganizationUnitIds = applyToAllOrganizationUnits ? new List<Guid>() : null
        };
    }

    private async Task<ProductCategory> CreateTestCategoryAsync()
    {
        var category = new ProductCategory(Guid.NewGuid(), "Test Category", $"CAT-{Guid.NewGuid():N}".Substring(0, 15));
        return await _categoryRepository.InsertAsync(category, autoSave: true);
    }

    /// <summary>bkz. REST-203 - Product artık fiyatsız şemsiye kayıt; dönen ProductVariant, Recipe.OutputProductVariantId/ProductOrganizationUnit'in referans aldığı asıl birim.</summary>
    private async Task<ProductVariant> CreateTestProductAsync(string name = "Test Product", string code = null, decimal price = 100m)
    {
        var category = await CreateTestCategoryAsync();
        code ??= $"PRD-{Guid.NewGuid():N}".Substring(0, 15);
        var product = new Product(Guid.NewGuid(), name, code, category.Id);
        await _productRepository.InsertAsync(product, autoSave: true);

        var variant = new ProductVariant(Guid.NewGuid(), product.Id, name: null, code, price, "pcs", "TRY", isDefault: true);
        return await _productVariantRepository.InsertAsync(variant, autoSave: true);
    }

    /// <summary>
    /// Madde 3: Maliyet artık Product üzerinde değil, şubeye özel ProductOrganizationUnit
    /// üzerinde (bkz. RecipeAppService.UpdateProductCostFromRecipeAsync).
    /// </summary>
    private async Task<decimal?> GetProductCostAsync(Guid productVariantId, Guid organizationUnitId)
    {
        var link = await _productOrganizationUnitRepository.FirstOrDefaultAsync(
            x => x.ProductVariantId == productVariantId && x.OrganizationUnitId == organizationUnitId);
        return link?.Cost;
    }

    /// <summary>
    /// Tenant geneli IngredientDefinition (isim/kod/temel birim) + o anki (current) OU
    /// bağlamı için bir stok kaydı (Ingredient) birlikte oluşturur. RecipeItem.IngredientDefinitionId
    /// artık Definition'ı işaret ettiği için testler bu metodun döndürdüğü Definition.Id'yi kullanır.
    /// </summary>
    private async Task<IngredientDefinition> CreateTestIngredientAsync(
        string name,
        string code,
        decimal unitCost,
        decimal wasteRate = 0,
        string currency = "TRY")
    {
        // Not: UnitOfMeasure.Gram gibi paylaşılan static örnekler yeniden kullanılmamalı - aynı
        // .NET nesne referansı birden fazla entity'ye (owned type) bağlanınca EF Core change
        // tracker'ı "key alanı değiştirilemez" hatası veriyor. Her ingredient için yeni bir
        // UnitOfMeasure örneği oluşturuluyor.
        var baseUnit = new UnitOfMeasure("g", "Gram", UnitType.Weight);
        var definition = new IngredientDefinition(Guid.NewGuid(), name, code, baseUnit);
        await _ingredientDefinitionRepository.InsertAsync(definition, autoSave: true);

        var stock = new Ingredient(Guid.NewGuid(), definition.Id, unitCost, currency, wasteRate);
        if (_currentOu.Id.HasValue)
        {
            stock.OrganizationUnitId = _currentOu.Id.Value;
        }
        await _ingredientRepository.InsertAsync(stock, autoSave: true);

        return definition;
    }

    private async Task<Ingredient> GetStockAsync(Guid ingredientDefinitionId)
    {
        return (await _ingredientRepository.GetListAsync(i => i.IngredientDefinitionId == ingredientDefinitionId)).Single();
    }

    #endregion
}
