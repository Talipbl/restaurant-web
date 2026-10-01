using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Restaurant.Inventory;
using Restaurant.Inventory.Entities;
using Restaurant.Products.Entities;
using Restaurant.Recipes.Dtos;
using Restaurant.Recipes.Repositories;
using Restaurant.Recipes.Services;
using Restaurant.Shared.Data;
using Shouldly;
using Volo.Abp;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Identity;
using Xunit;

namespace Restaurant.Recipes.Tests.ApplicationServices;

/// <summary>
/// bkz. REST-177 - reçete versiyonlama: versiyon üretim tetikleyicisi, boşluksuz/çakışmasız
/// versiyon aralıkları, GetVersionAtDateAsync/CompareVersionsAsync doğruluğu ve REST-202'nin
/// tek-aktif-reçete kuralının (her iki çıktı türü için) versiyonlama sonrası bozulmadığı.
/// </summary>
public class RecipeVersioning_Tests : RecipeIntegrationTestBase
{
    private readonly IRecipeAppService _recipeAppService;
    private readonly IRepository<Recipe, Guid> _recipeRepository;
    private readonly IRecipeVersionRepository _recipeVersionRepository;
    private readonly IRepository<Product, Guid> _productRepository;
    private readonly IRepository<ProductVariant, Guid> _productVariantRepository;
    private readonly IRepository<ProductCategory, Guid> _categoryRepository;
    private readonly IRepository<Ingredient, Guid> _ingredientRepository;
    private readonly IRepository<IngredientDefinition, Guid> _ingredientDefinitionRepository;
    private readonly IRepository<OrganizationUnit, Guid> _organizationUnitRepository;
    private readonly ICurrentOrganizationUnit _currentOu;

    private static readonly System.Reflection.PropertyInfo OuCodePropertyInfo =
        typeof(OrganizationUnit).GetProperty(nameof(OrganizationUnit.Code))!;
    private int _nextOuCode = 1;

    public RecipeVersioning_Tests()
    {
        _recipeAppService = GetRequiredService<IRecipeAppService>();
        _recipeRepository = GetRequiredService<IRepository<Recipe, Guid>>();
        _recipeVersionRepository = GetRequiredService<IRecipeVersionRepository>();
        _productRepository = GetRequiredService<IRepository<Product, Guid>>();
        _productVariantRepository = GetRequiredService<IRepository<ProductVariant, Guid>>();
        _categoryRepository = GetRequiredService<IRepository<ProductCategory, Guid>>();
        _ingredientRepository = GetRequiredService<IRepository<Ingredient, Guid>>();
        _ingredientDefinitionRepository = GetRequiredService<IRepository<IngredientDefinition, Guid>>();
        _organizationUnitRepository = GetRequiredService<IRepository<OrganizationUnit, Guid>>();
        _currentOu = GetRequiredService<ICurrentOrganizationUnit>();

        var defaultOu = WithUnitOfWorkAsync(async () =>
        {
            var ou = new OrganizationUnit(Guid.NewGuid(), "Versioning Test Branch");
            OuCodePropertyInfo.SetValue(ou, (_nextOuCode++).ToString());
            return await _organizationUnitRepository.InsertAsync(ou, autoSave: true);
        }).GetAwaiter().GetResult();
        _currentOu.Change(defaultOu.Id);
    }

    /// <summary>
    /// bkz. REST-201: GetVersionListAsync canlı sürümü de (ValidTo == null) ilk satır olarak döner.
    /// Buradaki testler KAPANMIŞ sürümleri (RecipeVersion satırlarını) sayar; canlı satırın varlığı
    /// burada doğrulanır, sayımın dışında tutulur.
    /// </summary>
    private async Task<List<RecipeVersionSummaryDto>> GetClosedVersionsAsync(Guid recipeId)
    {
        var all = await _recipeAppService.GetVersionListAsync(recipeId);
        all.Count(v => v.ValidTo == null).ShouldBe(1);
        all[0].ValidTo.ShouldBeNull();
        return all.Where(v => v.ValidTo != null).ToList();
    }

    #region Versiyon üretim tetikleyicisi

    [Fact]
    public async Task Should_Not_Create_Version_When_Only_Name_Or_Description_Changes()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var product = await CreateTestProductAsync();
            var ingredient = await CreateTestIngredientAsync("Ver Name Ingredient", "ING-VERNAME", unitCost: 5m);

            var created = await _recipeAppService.CreateAsync(new CreateRecipeDto
            {
                OutputProductVariantId = product.Id,
                Name = "Original Name",
                PortionSize = 1,
                PortionUnit = "pcs",
                Items = new List<CreateRecipeItemDto>
                {
                    new() { IngredientDefinitionId = ingredient.Id, Quantity = 10, UnitCode = "g" }
                }
            });

            await _recipeAppService.UpdateAsync(created.Id, new UpdateRecipeDto
            {
                Name = "Renamed",
                Description = "New description",
                PortionSize = 1,
                PortionUnit = "pcs",
                Items = new List<CreateRecipeItemDto>
                {
                    new() { IngredientDefinitionId = ingredient.Id, Quantity = 10, UnitCode = "g" }
                },
                SubRecipes = new List<CreateRecipeSubRecipeDto>()
            });

            var versions = await GetClosedVersionsAsync(created.Id);
            versions.ShouldBeEmpty();

            var recipe = await _recipeRepository.GetAsync(created.Id);
            recipe.CurrentVersionNumber.ShouldBe(1);
        });
    }

    [Fact]
    public async Task Should_Not_Create_Version_When_Only_DisplayOrder_Changes()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var product = await CreateTestProductAsync();
            var ingredientA = await CreateTestIngredientAsync("Order A", "ING-ORDA", unitCost: 1m);
            var ingredientB = await CreateTestIngredientAsync("Order B", "ING-ORDB", unitCost: 1m);

            var created = await _recipeAppService.CreateAsync(new CreateRecipeDto
            {
                OutputProductVariantId = product.Id,
                PortionSize = 1,
                PortionUnit = "pcs",
                Items = new List<CreateRecipeItemDto>
                {
                    new() { IngredientDefinitionId = ingredientA.Id, Quantity = 10, UnitCode = "g", DisplayOrder = 0 },
                    new() { IngredientDefinitionId = ingredientB.Id, Quantity = 20, UnitCode = "g", DisplayOrder = 1 }
                }
            });

            // Aynı kalemler, yalnızca DisplayOrder'ları takas edildi - içerik (IngredientDefinitionId/Quantity/
            // UnitCode/Notes) değişmedi.
            await _recipeAppService.UpdateAsync(created.Id, new UpdateRecipeDto
            {
                PortionSize = 1,
                PortionUnit = "pcs",
                Items = new List<CreateRecipeItemDto>
                {
                    new() { IngredientDefinitionId = ingredientA.Id, Quantity = 10, UnitCode = "g", DisplayOrder = 1 },
                    new() { IngredientDefinitionId = ingredientB.Id, Quantity = 20, UnitCode = "g", DisplayOrder = 0 }
                },
                SubRecipes = new List<CreateRecipeSubRecipeDto>()
            });

            var versions = await GetClosedVersionsAsync(created.Id);
            versions.ShouldBeEmpty();
        });
    }

    [Fact]
    public async Task Should_Create_New_Version_When_Item_Quantity_Changes()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var product = await CreateTestProductAsync();
            var ingredient = await CreateTestIngredientAsync("Ver Qty Ingredient", "ING-VERQTY", unitCost: 5m);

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

            await _recipeAppService.UpdateAsync(created.Id, new UpdateRecipeDto
            {
                PortionSize = 1,
                PortionUnit = "pcs",
                Items = new List<CreateRecipeItemDto>
                {
                    new() { IngredientDefinitionId = ingredient.Id, Quantity = 20, UnitCode = "g" }
                },
                SubRecipes = new List<CreateRecipeSubRecipeDto>()
            });

            var versions = await GetClosedVersionsAsync(created.Id);
            versions.Count.ShouldBe(1);
            versions[0].VersionNumber.ShouldBe(1);
            versions[0].ItemCount.ShouldBe(1);
            versions[0].SubRecipeCount.ShouldBe(0);

            var recipe = await _recipeRepository.GetAsync(created.Id);
            recipe.CurrentVersionNumber.ShouldBe(2);
        });
    }

    #endregion

    #region Boşluksuz/çakışmasız versiyon aralıkları

    [Fact]
    public async Task Should_Keep_Version_Ranges_Gapless_Across_Multiple_Structural_Updates()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var product = await CreateTestProductAsync();
            var ingredient = await CreateTestIngredientAsync("Gapless Ingredient", "ING-GAPLESS", unitCost: 1m);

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

            var createdRecipe = await _recipeRepository.GetAsync(created.Id);
            var t0 = createdRecipe.CurrentVersionValidFrom;

            await _recipeAppService.UpdateAsync(created.Id, new UpdateRecipeDto
            {
                PortionSize = 1,
                PortionUnit = "pcs",
                Items = new List<CreateRecipeItemDto>
                {
                    new() { IngredientDefinitionId = ingredient.Id, Quantity = 20, UnitCode = "g" }
                },
                SubRecipes = new List<CreateRecipeSubRecipeDto>()
            });

            await _recipeAppService.UpdateAsync(created.Id, new UpdateRecipeDto
            {
                PortionSize = 1,
                PortionUnit = "pcs",
                Items = new List<CreateRecipeItemDto>
                {
                    new() { IngredientDefinitionId = ingredient.Id, Quantity = 30, UnitCode = "g" }
                },
                SubRecipes = new List<CreateRecipeSubRecipeDto>()
            });

            var versions = await GetClosedVersionsAsync(created.Id); // en yeni önce
            versions.Count.ShouldBe(2);

            var version2 = versions[0];
            var version1 = versions[1];
            version1.VersionNumber.ShouldBe(1);
            version2.VersionNumber.ShouldBe(2);

            var finalRecipe = await _recipeRepository.GetAsync(created.Id);

            version1.ValidFrom.ShouldBe(t0);
            version1.ValidTo.ShouldBe(version2.ValidFrom);
            version2.ValidTo.ShouldBe(finalRecipe.CurrentVersionValidFrom);
            finalRecipe.CurrentVersionNumber.ShouldBe(3);
        });
    }

    #endregion

    #region GetVersionAtDateAsync

    [Fact]
    public async Task GetVersionAtDateAsync_Should_Return_Current_Content_When_AsOf_Is_On_Or_After_Latest_Change()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var product = await CreateTestProductAsync();
            var ingredient = await CreateTestIngredientAsync("AtDate Current Ingredient", "ING-ATDATECUR", unitCost: 1m);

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

            await _recipeAppService.UpdateAsync(created.Id, new UpdateRecipeDto
            {
                PortionSize = 1,
                PortionUnit = "pcs",
                Items = new List<CreateRecipeItemDto>
                {
                    new() { IngredientDefinitionId = ingredient.Id, Quantity = 20, UnitCode = "g" }
                },
                SubRecipes = new List<CreateRecipeSubRecipeDto>()
            });

            // bkz. Clock.Now (RecipeAppService içinde CurrentVersionValidFrom'u besleyen kaynak)
            // sunucunun yerel saatini kullanabiliyor - DateTime.UtcNow ile karşılaştırmak Kind
            // uyuşmazlığına yol açabilir. Güncel içeriğin GEÇERLİ olduğu herhangi bir an için
            // recipe'nin KENDİ CurrentVersionValidFrom'undan türetilmiş bir zaman kullanılır.
            var finalRecipe = await _recipeRepository.GetAsync(created.Id);
            var detail = await _recipeAppService.GetVersionAtDateAsync(created.Id, finalRecipe.CurrentVersionValidFrom.AddSeconds(1));

            detail.IsCurrent.ShouldBeTrue();
            detail.VersionNumber.ShouldBe(2);
            detail.Items.Single().Quantity.ShouldBe(20);
        });
    }

    [Fact]
    public async Task GetVersionAtDateAsync_Should_Return_Historical_Content_For_Closed_Version_Range()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var product = await CreateTestProductAsync();
            var ingredient = await CreateTestIngredientAsync("AtDate Historical Ingredient", "ING-ATDATEHIST", unitCost: 1m);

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

            var createdRecipe = await _recipeRepository.GetAsync(created.Id);
            var t0 = createdRecipe.CurrentVersionValidFrom;

            await _recipeAppService.UpdateAsync(created.Id, new UpdateRecipeDto
            {
                PortionSize = 1,
                PortionUnit = "pcs",
                Items = new List<CreateRecipeItemDto>
                {
                    new() { IngredientDefinitionId = ingredient.Id, Quantity = 20, UnitCode = "g" }
                },
                SubRecipes = new List<CreateRecipeSubRecipeDto>()
            });

            var detail = await _recipeAppService.GetVersionAtDateAsync(created.Id, t0);

            detail.IsCurrent.ShouldBeFalse();
            detail.VersionNumber.ShouldBe(1);
            detail.Items.Single().Quantity.ShouldBe(10);
        });
    }

    [Fact]
    public async Task GetVersionAtDateAsync_Should_Throw_When_AsOf_Is_Before_Recipe_Existed()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var product = await CreateTestProductAsync();
            var ingredient = await CreateTestIngredientAsync("AtDate Before Ingredient", "ING-ATDATEBEF", unitCost: 1m);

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

            var createdRecipe = await _recipeRepository.GetAsync(created.Id);
            var beforeCreation = createdRecipe.CurrentVersionValidFrom.AddDays(-1);

            var exception = await Assert.ThrowsAsync<BusinessException>(async () =>
            {
                await _recipeAppService.GetVersionAtDateAsync(created.Id, beforeCreation);
            });

            exception.Code.ShouldBe("Recipe:NoVersionFoundForDate");
        });
    }

    #endregion

    #region CompareVersionsAsync

    [Fact]
    public async Task CompareVersionsAsync_Should_Report_Quantity_Change_And_CostPerPortion_Delta_With_Current_Prices()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var product = await CreateTestProductAsync();
            var ingredient = await CreateTestIngredientAsync("Compare Qty Ingredient", "ING-CMPQTY", unitCost: 5m);

            var created = await _recipeAppService.CreateAsync(new CreateRecipeDto
            {
                OutputProductVariantId = product.Id,
                PortionSize = 1,
                PortionUnit = "pcs",
                Items = new List<CreateRecipeItemDto>
                {
                    new() { IngredientDefinitionId = ingredient.Id, Quantity = 10, UnitCode = "g" } // 50 TRY
                }
            });

            await _recipeAppService.UpdateAsync(created.Id, new UpdateRecipeDto
            {
                PortionSize = 1,
                PortionUnit = "pcs",
                Items = new List<CreateRecipeItemDto>
                {
                    new() { IngredientDefinitionId = ingredient.Id, Quantity = 20, UnitCode = "g" } // 100 TRY
                },
                SubRecipes = new List<CreateRecipeSubRecipeDto>()
            });

            var compare = await _recipeAppService.CompareVersionsAsync(created.Id, new CompareRecipeVersionsDto
            {
                FromVersionNumber = 1,
                ToVersionNumber = null // canlı (güncel)
            });

            compare.IsFromCurrent.ShouldBeFalse();
            compare.IsToCurrent.ShouldBeTrue();
            compare.FromCostPerPortion.ShouldBe(50m);
            compare.ToCostPerPortion.ShouldBe(100m);
            compare.CostPerPortionDifference.ShouldBe(50m);

            compare.AddedItems.ShouldBeEmpty();
            compare.RemovedItems.ShouldBeEmpty();
            var changed = compare.ChangedItems.Single();
            changed.IngredientDefinitionId.ShouldBe(ingredient.Id);
            changed.OldQuantity.ShouldBe(10);
            changed.NewQuantity.ShouldBe(20);
            changed.OldCost.ShouldBe(50m);
            changed.NewCost.ShouldBe(100m);
        });
    }

    [Fact]
    public async Task CompareVersionsAsync_Should_Report_Added_And_Removed_Items()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var product = await CreateTestProductAsync();
            var keptIngredient = await CreateTestIngredientAsync("Compare Kept Ingredient", "ING-CMPKEEP", unitCost: 1m);
            var removedIngredient = await CreateTestIngredientAsync("Compare Removed Ingredient", "ING-CMPREM", unitCost: 2m);
            var addedIngredient = await CreateTestIngredientAsync("Compare Added Ingredient", "ING-CMPADD", unitCost: 3m);

            var created = await _recipeAppService.CreateAsync(new CreateRecipeDto
            {
                OutputProductVariantId = product.Id,
                PortionSize = 1,
                PortionUnit = "pcs",
                Items = new List<CreateRecipeItemDto>
                {
                    new() { IngredientDefinitionId = keptIngredient.Id, Quantity = 10, UnitCode = "g" },
                    new() { IngredientDefinitionId = removedIngredient.Id, Quantity = 10, UnitCode = "g" }
                }
            });

            await _recipeAppService.UpdateAsync(created.Id, new UpdateRecipeDto
            {
                PortionSize = 1,
                PortionUnit = "pcs",
                Items = new List<CreateRecipeItemDto>
                {
                    new() { IngredientDefinitionId = keptIngredient.Id, Quantity = 10, UnitCode = "g" },
                    new() { IngredientDefinitionId = addedIngredient.Id, Quantity = 5, UnitCode = "g" }
                },
                SubRecipes = new List<CreateRecipeSubRecipeDto>()
            });

            var compare = await _recipeAppService.CompareVersionsAsync(created.Id, new CompareRecipeVersionsDto
            {
                FromVersionNumber = 1,
                ToVersionNumber = null
            });

            compare.ChangedItems.ShouldBeEmpty();
            compare.AddedItems.Single().IngredientDefinitionId.ShouldBe(addedIngredient.Id);
            compare.RemovedItems.Single().IngredientDefinitionId.ShouldBe(removedIngredient.Id);
        });
    }

    [Fact]
    public async Task CompareVersionsAsync_Should_Throw_When_VersionNumber_Does_Not_Exist()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var product = await CreateTestProductAsync();
            var ingredient = await CreateTestIngredientAsync("Compare Unknown Ingredient", "ING-CMPUNK", unitCost: 1m);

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

            var exception = await Assert.ThrowsAsync<BusinessException>(async () =>
            {
                await _recipeAppService.CompareVersionsAsync(created.Id, new CompareRecipeVersionsDto
                {
                    FromVersionNumber = 99,
                    ToVersionNumber = null
                });
            });

            exception.Code.ShouldBe("Recipe:RecipeVersionNotFound");
        });
    }

    #endregion

    #region REST-202 regresyonu: versiyonlama sonrası tek aktif reçete kuralı bozulmamalı

    /// <summary>
    /// bkz. REST-202 notu (REST-177'yi bloke eden açıklama): ProductConsumptionResolver.
    /// FindApplicableRecipeAsync `OutputProductVariantId == productId &amp;&amp; IsActive` filtresiyle aday
    /// çekip FirstOrDefault alıyor - versiyonlama Recipe.Id'yi hiç değiştirmediği (RecipeVersion
    /// AYRI bir aggregate) sürece bu sorgu her zaman tek bir satır bulmalı.
    /// </summary>
    [Fact]
    public async Task Should_Keep_Single_Active_Recipe_Row_Per_Product_Across_Multiple_Structural_Updates()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var product = await CreateTestProductAsync();
            var ingredient = await CreateTestIngredientAsync("Regression Product Ingredient", "ING-REGPRD", unitCost: 1m);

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

            for (var qty = 20; qty <= 40; qty += 10)
            {
                await _recipeAppService.UpdateAsync(created.Id, new UpdateRecipeDto
                {
                    PortionSize = 1,
                    PortionUnit = "pcs",
                    Items = new List<CreateRecipeItemDto>
                    {
                        new() { IngredientDefinitionId = ingredient.Id, Quantity = qty, UnitCode = "g" }
                    },
                    SubRecipes = new List<CreateRecipeSubRecipeDto>()
                });
            }

            var activeRecipes = await _recipeRepository.GetListAsync(r => r.OutputProductVariantId == product.Id && r.IsActive);
            activeRecipes.Count.ShouldBe(1);
            activeRecipes.Single().Id.ShouldBe(created.Id);

            var recipe = await _recipeRepository.GetAsync(created.Id);
            recipe.CurrentVersionNumber.ShouldBe(4); // 1 (oluşturma) + 3 yapısal güncelleme

            var versions = await GetClosedVersionsAsync(created.Id);
            versions.Count.ShouldBe(3);
        });
    }

    /// <summary>Aynı regresyon, REST-202'nin ikinci çıktı türü (ara ürün) için.</summary>
    [Fact]
    public async Task Should_Keep_Single_Active_Recipe_Row_Per_IntermediateIngredient_Across_Multiple_Structural_Updates()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var ingredient = await CreateTestIngredientAsync("Regression Output Item Ingredient", "ING-REGOUTITEM", unitCost: 1m);
            var output = await CreateTestIngredientAsync("Regression Output", "ING-REGOUT", unitCost: 1m);

            var created = await _recipeAppService.CreateAsync(new CreateRecipeDto
            {
                PortionSize = 1,
                PortionUnit = "g",
                Items = new List<CreateRecipeItemDto>
                {
                    new() { IngredientDefinitionId = ingredient.Id, Quantity = 10, UnitCode = "g" }
                },
                OutputIngredientDefinitionId = output.Id
            });

            for (var qty = 20; qty <= 40; qty += 10)
            {
                await _recipeAppService.UpdateAsync(created.Id, new UpdateRecipeDto
                {
                    PortionSize = 1,
                    PortionUnit = "g",
                    Items = new List<CreateRecipeItemDto>
                    {
                        new() { IngredientDefinitionId = ingredient.Id, Quantity = qty, UnitCode = "g" }
                    },
                    SubRecipes = new List<CreateRecipeSubRecipeDto>(),
                    OutputIngredientDefinitionId = output.Id
                });
            }

            var activeRecipes = await _recipeRepository.GetListAsync(
                r => r.OutputIngredientDefinitionId == output.Id && r.IsActive);
            activeRecipes.Count.ShouldBe(1);
            activeRecipes.Single().Id.ShouldBe(created.Id);

            var recipe = await _recipeRepository.GetAsync(created.Id);
            recipe.CurrentVersionNumber.ShouldBe(4); // 1 (oluşturma) + 3 yapısal güncelleme
        });
    }

    #endregion

    #region Helpers

    private async Task<ProductCategory> CreateTestCategoryAsync()
    {
        var category = new ProductCategory(Guid.NewGuid(), "Test Category", $"CAT-{Guid.NewGuid():N}".Substring(0, 15));
        return await _categoryRepository.InsertAsync(category, autoSave: true);
    }

    /// <summary>bkz. REST-203 - Product artık fiyatsız şemsiye kayıt; dönen ProductVariant, Recipe.OutputProductVariantId'nin referans aldığı asıl birim.</summary>
    private async Task<ProductVariant> CreateTestProductAsync(string name = "Test Product", string code = null)
    {
        var category = await CreateTestCategoryAsync();
        code ??= $"PRD-{Guid.NewGuid():N}".Substring(0, 15);
        var product = new Product(Guid.NewGuid(), name, code, category.Id);
        await _productRepository.InsertAsync(product, autoSave: true);

        var variant = new ProductVariant(Guid.NewGuid(), product.Id, name: null, code, price: 100m, "pcs", "TRY", isDefault: true);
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
