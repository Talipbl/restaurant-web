using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Restaurant.Inventory;
using Restaurant.Inventory.Entities;
using Restaurant.Products.Entities;
using Restaurant.Recipes.BackgroundJobs;
using Restaurant.Recipes.Dtos;
using Restaurant.Recipes.Features;
using Restaurant.Recipes.Services;
using Restaurant.Recipes.Tests.Fakes;
using Restaurant.Shared.Data;
using Restaurant.Shared.Organizations;
using Shouldly;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Features;
using Volo.Abp.Identity;
using Xunit;

namespace Restaurant.Recipes.Tests.BackgroundJobs;

/// <summary>
/// bkz. REST-178 - RecalculateRecipeCostsJob'ın doğrudan/dolaylı (alt-reçete zinciri) etkilenen
/// reçeteleri doğru bulup ProductOrganizationUnit.Cost'u yeniden hesapladığını ve tenant geneli
/// bir reçete silindiğinde ÇOK ŞUBELİ maliyet temizliğinin (SourceRecipeId üzerinden, eski
/// IsTenantWide dallanmasının aksine) doğru çalıştığını doğrular.
/// </summary>
public class RecalculateRecipeCostsJob_Tests : RecipeIntegrationTestBase
{
    private readonly IRecipeAppService _recipeAppService;
    private readonly RecalculateRecipeCostsJob _job;
    private readonly IRepository<Ingredient, Guid> _ingredientRepository;
    private readonly IRepository<IngredientDefinition, Guid> _ingredientDefinitionRepository;
    private readonly IRepository<Product, Guid> _productRepository;
    private readonly IRepository<ProductVariant, Guid> _productVariantRepository;
    private readonly IRepository<ProductCategory, Guid> _categoryRepository;
    private readonly IRepository<ProductOrganizationUnit, Guid> _productOrganizationUnitRepository;
    private readonly IRepository<OrganizationUnit, Guid> _organizationUnitRepository;
    private readonly ICurrentOrganizationUnit _currentOu;
    private readonly FakeFeatureChecker _featureChecker;

    private static readonly System.Reflection.PropertyInfo OuCodePropertyInfo =
        typeof(OrganizationUnit).GetProperty(nameof(OrganizationUnit.Code))!;
    private int _nextOuCode = 1;

    public RecalculateRecipeCostsJob_Tests()
    {
        _recipeAppService = GetRequiredService<IRecipeAppService>();
        _job = GetRequiredService<RecalculateRecipeCostsJob>();
        _ingredientRepository = GetRequiredService<IRepository<Ingredient, Guid>>();
        _ingredientDefinitionRepository = GetRequiredService<IRepository<IngredientDefinition, Guid>>();
        _productRepository = GetRequiredService<IRepository<Product, Guid>>();
        _productVariantRepository = GetRequiredService<IRepository<ProductVariant, Guid>>();
        _categoryRepository = GetRequiredService<IRepository<ProductCategory, Guid>>();
        _productOrganizationUnitRepository = GetRequiredService<IRepository<ProductOrganizationUnit, Guid>>();
        _organizationUnitRepository = GetRequiredService<IRepository<OrganizationUnit, Guid>>();
        _currentOu = GetRequiredService<ICurrentOrganizationUnit>();
        _featureChecker = (FakeFeatureChecker)GetRequiredService<IFeatureChecker>();

        var defaultOu = WithUnitOfWorkAsync(() => CreateTestOrganizationUnitAsync("Default Job Test Branch"))
            .GetAwaiter().GetResult();
        _currentOu.Change(defaultOu.Id);
    }

    /// <summary>
    /// bkz. background job'lar (ABP: gerçek BackgroundJobExecuter) her zaman KENDİ ayrı unit-of-
    /// work'ünde çalışır - kuyruğa bırakan isteğin UOW'undan bağımsız. Testte bu, kurulum/job/
    /// doğrulama için AYRI WithUnitOfWorkAsync blokları kullanılarak simüle edilir.
    /// </summary>
    [Fact]
    public async Task Should_Recalculate_ProductCost_For_Recipe_Directly_Using_Changed_Ingredient()
    {
        Guid productId = default, recipeId = default, ingredientDefinitionId = default;

        await WithUnitOfWorkAsync(async () =>
        {
            var product = await CreateTestProductAsync();
            var ingredient = await CreateTestIngredientAsync("Job Direct Ingredient", "ING-JOBDIRECT", unitCost: 5m);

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

            await ChangeIngredientUnitCostAsync(ingredient.Id, 8m);

            productId = product.Id;
            recipeId = recipe.Id;
            ingredientDefinitionId = ingredient.Id;
        });

        await WithUnitOfWorkAsync(() => _job.ExecuteAsync(new RecalculateRecipeCostsJobArgs
        {
            IngredientDefinitionIds = new List<Guid> { ingredientDefinitionId }
        }));

        await WithUnitOfWorkAsync(async () =>
        {
            var link = await GetProductOrganizationUnitAsync(productId, _currentOu.Id!.Value);
            link.ShouldNotBeNull();
            link!.Cost.ShouldBe(80m); // 10g * 8 TRY/g
            link.SourceRecipeId.ShouldBe(recipeId);
        });
    }

    /// <summary>bkz. REST-262 - KARAR: sessizce atla. Recipe feature kapalıyken job hiçbir şeyi
    /// yeniden hesaplamamalı (kimse bu türetilmiş veriyi görmeyecek).</summary>
    [Fact]
    public async Task ExecuteAsync_Should_Not_Recalculate_When_Recipe_Feature_Disabled()
    {
        Guid productId = default, ingredientDefinitionId = default;

        await WithUnitOfWorkAsync(async () =>
        {
            var product = await CreateTestProductAsync();
            var ingredient = await CreateTestIngredientAsync("Job Disabled Feature Ingredient", "ING-JOBDISABLED", unitCost: 5m);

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

            await ChangeIngredientUnitCostAsync(ingredient.Id, 8m);

            productId = product.Id;
            ingredientDefinitionId = ingredient.Id;
        });

        _featureChecker.SetEnabled(RecipeFeatures.GroupName, false);
        try
        {
            await WithUnitOfWorkAsync(() => _job.ExecuteAsync(new RecalculateRecipeCostsJobArgs
            {
                IngredientDefinitionIds = new List<Guid> { ingredientDefinitionId }
            }));
        }
        finally
        {
            _featureChecker.SetEnabled(RecipeFeatures.GroupName, true);
        }

        await WithUnitOfWorkAsync(async () =>
        {
            // Job hiç çalışmadığı için maliyet snapshot'ı hiç oluşmadı (Cost null kaldı).
            var link = await GetProductOrganizationUnitAsync(productId, _currentOu.Id!.Value);
            link?.Cost.ShouldBeNull();
        });
    }

    /// <summary>
    /// Zincir: Malzeme X -> Sub reçete S (X'i doğrudan kullanır) -> Üst reçete A (S'yi alt reçete
    /// olarak kullanır, çıktısı Product). X'in maliyeti değiştiğinde job, S üzerinden A'ya kadar
    /// (GetListBySubRecipeIdAsync ile) yukarı doğru yürüyüp A'nın ürün maliyetini de güncellemeli.
    /// </summary>
    [Fact]
    public async Task Should_Recalculate_ProductCost_For_Recipe_Using_SubRecipe_Indirectly()
    {
        Guid productId = default, ingredientXDefinitionId = default;

        await WithUnitOfWorkAsync(async () =>
        {
            var ingredientX = await CreateTestIngredientAsync("Job Chain Ingredient X", "ING-JOBCHAINX", unitCost: 2m);

            // Sub reçete - phantom (çıktısı yok, yalnızca alt reçete olarak kullanılır).
            var subRecipe = await _recipeAppService.CreateAsync(new CreateRecipeDto
            {
                Name = "Job Chain Sub Recipe",
                PortionSize = 100,
                PortionUnit = "g",
                Items = new List<CreateRecipeItemDto>
                {
                    new() { IngredientDefinitionId = ingredientX.Id, Quantity = 100, UnitCode = "g" } // 100g * 2 TRY/g = 200 TRY / 100g porsiyon
                }
            });

            var stableIngredient = await CreateTestIngredientAsync("Job Chain Stable Ingredient", "ING-JOBCHAINSTABLE", unitCost: 1m);
            var product = await CreateTestProductAsync("Job Chain Product", "PRD-JOBCHAIN");

            var parentRecipe = await _recipeAppService.CreateAsync(new CreateRecipeDto
            {
                OutputProductVariantId = product.Id,
                PortionSize = 1,
                PortionUnit = "pcs",
                Items = new List<CreateRecipeItemDto>
                {
                    new() { IngredientDefinitionId = stableIngredient.Id, Quantity = 10, UnitCode = "g" } // 10 TRY - değişmeyecek
                },
                SubRecipes = new List<CreateRecipeSubRecipeDto>
                {
                    new() { SubRecipeId = subRecipe.Id, Quantity = 50 } // subRecipe'nin 50g'ı
                }
            });

            // Başlangıç: 10 (stable) + (50 * 2 TRY/g) = 10 + 100 = 110 TRY.
            await _recipeAppService.UpdateProductCostFromRecipeAsync(parentRecipe.Id);
            (await GetProductOrganizationUnitAsync(product.Id, _currentOu.Id!.Value))!.Cost.ShouldBe(110m);

            // X'in maliyeti 2 -> 5 TRY/g olsun: subRecipe artık 500 TRY/100g, 50g kullanım = 250 TRY katkı.
            await ChangeIngredientUnitCostAsync(ingredientX.Id, 5m);

            productId = product.Id;
            ingredientXDefinitionId = ingredientX.Id;
        });

        await WithUnitOfWorkAsync(() => _job.ExecuteAsync(new RecalculateRecipeCostsJobArgs
        {
            IngredientDefinitionIds = new List<Guid> { ingredientXDefinitionId }
        }));

        await WithUnitOfWorkAsync(async () =>
        {
            var link = await GetProductOrganizationUnitAsync(productId, _currentOu.Id!.Value);
            link.ShouldNotBeNull();
            link!.Cost.ShouldBe(260m); // 10 (stable) + 250 (sub reçete katkısı)
        });
    }

    /// <summary>
    /// bkz. REST-178 kabul kriteri - tenant geneli bir reçete silindiğinde, o reçeteden GERÇEKTEN
    /// maliyet almış TÜM şubeler (birden fazla olsa bile) doğru temizlenir. Eski davranışta
    /// (IsTenantWide dallanması) bu senaryoda HİÇBİR şube temizlenmiyordu - bu testin regresyonu.
    /// </summary>
    [Fact]
    public async Task Should_Clear_Cost_On_All_Branches_When_TenantWide_Recipe_Is_Deleted()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var branch1 = await CreateTestOrganizationUnitAsync();
            var branch2 = await CreateTestOrganizationUnitAsync();
            var product = await CreateTestProductAsync();

            // Aynı tanım her iki şubede de stoklu.
            _currentOu.Change(branch1.Id);
            var definition = await CreateTestIngredientAsync("Job Delete Ingredient", "ING-JOBDEL", unitCost: 3m);

            var branch2Stock = new Ingredient(Guid.NewGuid(), definition.Id, unitCost: 3m, currency: "TRY");
            branch2Stock.OrganizationUnitId = branch2.Id;
            await _ingredientRepository.InsertAsync(branch2Stock, autoSave: true);

            var recipe = await _recipeAppService.CreateAsync(new CreateRecipeDto
            {
                OutputProductVariantId = product.Id,
                PortionSize = 1,
                PortionUnit = "pcs",
                Items = new List<CreateRecipeItemDto>
                {
                    new() { IngredientDefinitionId = definition.Id, Quantity = 10, UnitCode = "g" }
                },
                OrganizationUnitIds = new List<Guid>() // tenant geneli
            });

            await _recipeAppService.UpdateProductCostFromRecipeAsync(recipe.Id);

            (await GetProductOrganizationUnitAsync(product.Id, branch1.Id))!.Cost.ShouldBe(30m);
            (await GetProductOrganizationUnitAsync(product.Id, branch2.Id))!.Cost.ShouldBe(30m);

            await _recipeAppService.DeleteAsync(recipe.Id);

            (await GetProductOrganizationUnitAsync(product.Id, branch1.Id))!.Cost.ShouldBeNull();
            (await GetProductOrganizationUnitAsync(product.Id, branch2.Id))!.Cost.ShouldBeNull();
        });
    }

    #region Helpers

    private async Task ChangeIngredientUnitCostAsync(Guid ingredientDefinitionId, decimal newUnitCost)
    {
        var stock = (await _ingredientRepository.GetListAsync(i => i.IngredientDefinitionId == ingredientDefinitionId)).Single();
        stock.SetUnitCost(newUnitCost, stock.Currency);
        await _ingredientRepository.UpdateAsync(stock, autoSave: true);
    }

    private async Task<ProductOrganizationUnit?> GetProductOrganizationUnitAsync(Guid productVariantId, Guid organizationUnitId)
    {
        return await _productOrganizationUnitRepository.FirstOrDefaultAsync(
            x => x.ProductVariantId == productVariantId && x.OrganizationUnitId == organizationUnitId);
    }

    private async Task<OrganizationUnit> CreateTestOrganizationUnitAsync(string displayName = "Test Branch")
    {
        var ou = new OrganizationUnit(Guid.NewGuid(), displayName);
        OuCodePropertyInfo.SetValue(ou, (_nextOuCode++).ToString());
        return await _organizationUnitRepository.InsertAsync(ou, autoSave: true);
    }

    private async Task<ProductCategory> CreateTestCategoryAsync()
    {
        var category = new ProductCategory(Guid.NewGuid(), "Test Category", $"CAT-{Guid.NewGuid():N}".Substring(0, 15));
        return await _categoryRepository.InsertAsync(category, autoSave: true);
    }

    private async Task<ProductVariant> CreateTestProductAsync(string name = "Test Product", string code = null)
    {
        var category = await CreateTestCategoryAsync();
        code ??= $"PRD-{Guid.NewGuid():N}".Substring(0, 15);
        var product = new Product(Guid.NewGuid(), name, code, category.Id);
        await _productRepository.InsertAsync(product, autoSave: true);

        var variant = new ProductVariant(Guid.NewGuid(), product.Id, name: null, code, 100m, "pcs", "TRY", isDefault: true);
        return await _productVariantRepository.InsertAsync(variant, autoSave: true);
    }

    private async Task<IngredientDefinition> CreateTestIngredientAsync(
        string name,
        string code,
        decimal unitCost,
        string currency = "TRY")
    {
        var baseUnit = new UnitOfMeasure("g", "Gram", UnitType.Weight);
        var definition = new IngredientDefinition(Guid.NewGuid(), name, code, baseUnit);
        await _ingredientDefinitionRepository.InsertAsync(definition, autoSave: true);

        var stock = new Ingredient(Guid.NewGuid(), definition.Id, unitCost, currency, wasteRate: 0);
        if (_currentOu.Id.HasValue)
        {
            stock.OrganizationUnitId = _currentOu.Id.Value;
        }
        await _ingredientRepository.InsertAsync(stock, autoSave: true);

        return definition;
    }

    #endregion
}
