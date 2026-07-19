using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Restaurant.Inventory;
using Restaurant.Inventory.Entities;
using Restaurant.Products.Entities;
using Restaurant.Recipes.Dtos;
using Restaurant.Recipes.Services;
using Shouldly;
using Volo.Abp;
using Volo.Abp.Domain.Entities;
using Volo.Abp.Domain.Repositories;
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
    private readonly IRepository<ProductCategory, Guid> _categoryRepository;
    private readonly IRepository<Ingredient, Guid> _ingredientRepository;

    public RecipeAppService_Tests()
    {
        _recipeAppService = GetRequiredService<IRecipeAppService>();
        _recipeRepository = GetRequiredService<IRepository<Recipe, Guid>>();
        _productRepository = GetRequiredService<IRepository<Product, Guid>>();
        _categoryRepository = GetRequiredService<IRepository<ProductCategory, Guid>>();
        _ingredientRepository = GetRequiredService<IRepository<Ingredient, Guid>>();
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
                ProductId = product.Id,
                Name = "Test Recipe",
                PortionSize = 1,
                PortionUnit = "pcs",
                Items = new List<CreateRecipeItemDto>
                {
                    new() { IngredientId = ingredient.Id, Quantity = 100, UnitCode = "g" }
                }
            });

            dto.ShouldNotBeNull();
            dto.Id.ShouldNotBe(Guid.Empty);
            dto.ProductId.ShouldBe(product.Id);
            dto.ProductName.ShouldBe(product.Name);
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
                    ProductId = Guid.NewGuid(),
                    PortionSize = 1,
                    PortionUnit = "pcs",
                    Items = new List<CreateRecipeItemDto>
                    {
                        new() { IngredientId = ingredient.Id, Quantity = 10, UnitCode = "g" }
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
                    ProductId = product.Id,
                    PortionSize = 1,
                    PortionUnit = "pcs",
                    Items = new List<CreateRecipeItemDto>
                    {
                        new() { IngredientId = Guid.NewGuid(), Quantity = 10, UnitCode = "g" }
                    }
                });
            });

            exception.Code.ShouldBe("Recipe:InvalidIngredients");
        });
    }

    [Fact]
    public async Task Should_Throw_When_Creating_Recipe_With_Inactive_Ingredient()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var product = await CreateTestProductAsync();
            var ingredient = await CreateTestIngredientAsync("Inactive Ingredient", "ING-INACT", unitCost: 2m);
            ingredient.Deactivate();
            await _ingredientRepository.UpdateAsync(ingredient, autoSave: true);

            var exception = await Assert.ThrowsAsync<BusinessException>(async () =>
            {
                await _recipeAppService.CreateAsync(new CreateRecipeDto
                {
                    ProductId = product.Id,
                    PortionSize = 1,
                    PortionUnit = "pcs",
                    Items = new List<CreateRecipeItemDto>
                    {
                        new() { IngredientId = ingredient.Id, Quantity = 10, UnitCode = "g" }
                    }
                });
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
                    ProductId = product.Id,
                    PortionSize = 1,
                    PortionUnit = "pcs",
                    Items = new List<CreateRecipeItemDto>
                    {
                        new() { IngredientId = ingredient.Id, Quantity = 10, UnitCode = "invalid" }
                    }
                });
            });

            exception.Code.ShouldBe("Recipe:InvalidUnit");
        });
    }

    [Fact]
    public async Task Should_Throw_When_Ingredients_Have_Mixed_Currency()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var product = await CreateTestProductAsync();
            var tryIngredient = await CreateTestIngredientAsync("TRY Ingredient", "ING-TRY", unitCost: 5m, currency: "TRY");
            var usdIngredient = await CreateTestIngredientAsync("USD Ingredient", "ING-USD", unitCost: 5m, currency: "USD");

            var exception = await Assert.ThrowsAsync<BusinessException>(async () =>
            {
                await _recipeAppService.CreateAsync(new CreateRecipeDto
                {
                    ProductId = product.Id,
                    PortionSize = 1,
                    PortionUnit = "pcs",
                    Items = new List<CreateRecipeItemDto>
                    {
                        new() { IngredientId = tryIngredient.Id, Quantity = 10, UnitCode = "g" },
                        new() { IngredientId = usdIngredient.Id, Quantity = 10, UnitCode = "g" }
                    }
                });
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
                ProductId = product.Id,
                PortionSize = 1,
                PortionUnit = "pcs",
                Items = new List<CreateRecipeItemDto>
                {
                    new() { IngredientId = ingredient.Id, Quantity = 100, UnitCode = "g" }
                }
            });

            var costDto = await _recipeAppService.CalculateCostAsync(dto.Id);

            costDto.TotalCost.ShouldBe(1250m);
            costDto.CostPerPortion.ShouldBe(1250m);
            costDto.ItemCosts.Single().TotalCost.ShouldBe(1250m);
        });
    }

    [Fact]
    public async Task Should_Update_Product_Cost_When_Creating_Recipe()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var product = await CreateTestProductAsync();
            var ingredient = await CreateTestIngredientAsync("Cost Ingredient", "ING-COST", unitCost: 2m);

            await _recipeAppService.CreateAsync(new CreateRecipeDto
            {
                ProductId = product.Id,
                PortionSize = 1,
                PortionUnit = "pcs",
                Items = new List<CreateRecipeItemDto>
                {
                    new() { IngredientId = ingredient.Id, Quantity = 50, UnitCode = "g" }
                }
            });

            var reloadedProduct = await _productRepository.GetAsync(product.Id);
            reloadedProduct.Cost.ShouldNotBeNull();
            reloadedProduct.Cost.ShouldBe(100m); // 50g * 2 TRY/g, fire yok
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
                ProductId = product.Id,
                PortionSize = 1,
                PortionUnit = "pcs",
                Items = new List<CreateRecipeItemDto>
                {
                    new() { IngredientId = ingredient.Id, Quantity = 10, UnitCode = "g" }
                }
            });

            var fetched = await _recipeAppService.GetAsync(created.Id);

            fetched.ProductName.ShouldBe(product.Name);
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

            var result = await _recipeAppService.GetListAsync(new GetRecipeListDto { ProductId = product1.Id });

            result.Items.ShouldContain(r => r.Id == recipe1.Id);
            result.Items.ShouldAllBe(r => r.ProductId == product1.Id);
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

    #endregion

    #region Update

    [Fact]
    public async Task Should_Update_Recipe_Fields_And_Recalculate_Cost()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var product = await CreateTestProductAsync();
            var ingredient1 = await CreateTestIngredientAsync("Update Ingredient 1", "ING-UPD1", unitCost: 1m);
            var ingredient2 = await CreateTestIngredientAsync("Update Ingredient 2", "ING-UPD2", unitCost: 4m);

            var created = await _recipeAppService.CreateAsync(new CreateRecipeDto
            {
                ProductId = product.Id,
                PortionSize = 1,
                PortionUnit = "pcs",
                Items = new List<CreateRecipeItemDto>
                {
                    new() { IngredientId = ingredient1.Id, Quantity = 10, UnitCode = "g" }
                }
            });

            var updated = await _recipeAppService.UpdateAsync(created.Id, new UpdateRecipeDto
            {
                Name = "Renamed Recipe",
                PortionSize = 1,
                PortionUnit = "pcs",
                Items = new List<CreateRecipeItemDto>
                {
                    new() { IngredientId = ingredient2.Id, Quantity = 25, UnitCode = "g" }
                },
                SubrecipeIds = new List<Guid>()
            });

            updated.Name.ShouldBe("Renamed Recipe");
            updated.Items.Single().IngredientId.ShouldBe(ingredient2.Id);

            var reloadedProduct = await _productRepository.GetAsync(product.Id);
            reloadedProduct.Cost.ShouldBe(100m); // 25g * 4 TRY/g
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
                ProductId = product.Id,
                PortionSize = 1,
                PortionUnit = "pcs",
                Items = new List<CreateRecipeItemDto>
                {
                    new() { IngredientId = ingredient.Id, Quantity = 10, UnitCode = "g" }
                }
            });

            // Maliyeti manuel olarak bozup endpoint'in senkronize ettiğini doğrula
            var product2 = await _productRepository.GetAsync(product.Id);
            product2.UpdateCost(0m);
            await _productRepository.UpdateAsync(product2, autoSave: true);

            await _recipeAppService.UpdateProductCostFromRecipeAsync(created.Id);

            var reloadedProduct = await _productRepository.GetAsync(product.Id);
            reloadedProduct.Cost.ShouldBe(30m); // 10g * 3 TRY/g
        });
    }

    #endregion

    #region Bilinen hatalar (RED - şu anki kodda başarısız olması beklenir)

    /// <summary>
    /// UpdateRecipeDto.SubrecipeIds nullable ve UpdateAsync bunu doğrudan
    /// recipe.SetSubRecipes(input.SubrecipeIds) ile set ediyor. Client bu alanı göndermezse
    /// (null) Subrecipes alanına JSON "null" string'i yazılır; RecipeManager.ValidateRecipeStructure
    /// içindeki JsonSerializer.Deserialize&lt;List&lt;Guid&gt;&gt;("null").GroupBy(...) çağrısı
    /// null üzerinde ArgumentNullException fırlatır (LINQ GroupBy null kaynağı reddediyor).
    /// Bu test şu anki kodda BAŞARISIZ olması beklenir.
    /// </summary>
    [Fact]
    public async Task Should_Not_Throw_When_Updating_Recipe_With_Null_SubrecipeIds()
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
                        new() { IngredientId = ingredient.Id, Quantity = 10, UnitCode = "g" }
                    },
                    SubrecipeIds = null
                });
            });

            exception.ShouldBeNull();
        });
    }

    /// <summary>
    /// DeleteAsync, sildiği recipe'ye bağlı Product.Cost alanını sıfırlamıyor/güncellemiyor;
    /// recipe silindikten sonra ürünün maliyet bilgisi bayat (stale) kalıyor.
    /// Bu test şu anki kodda BAŞARISIZ olması beklenir.
    /// </summary>
    [Fact]
    public async Task Should_Reset_Product_Cost_When_Recipe_Is_Deleted()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var product = await CreateTestProductAsync();
            var ingredient = await CreateTestIngredientAsync("Stale Cost Ingredient", "ING-STALE", unitCost: 5m);

            var created = await _recipeAppService.CreateAsync(new CreateRecipeDto
            {
                ProductId = product.Id,
                PortionSize = 1,
                PortionUnit = "pcs",
                Items = new List<CreateRecipeItemDto>
                {
                    new() { IngredientId = ingredient.Id, Quantity = 10, UnitCode = "g" }
                }
            });

            await _recipeAppService.DeleteAsync(created.Id);

            var reloadedProduct = await _productRepository.GetAsync(product.Id);
            reloadedProduct.Cost.ShouldBeNull();
        });
    }

    #endregion

    #region Helpers

    private static CreateRecipeDto NewRecipe(Guid productId, Guid ingredientId, decimal quantity = 10)
    {
        return new CreateRecipeDto
        {
            ProductId = productId,
            PortionSize = 1,
            PortionUnit = "pcs",
            Items = new List<CreateRecipeItemDto>
            {
                new() { IngredientId = ingredientId, Quantity = quantity, UnitCode = "g" }
            }
        };
    }

    private async Task<ProductCategory> CreateTestCategoryAsync()
    {
        var category = new ProductCategory(Guid.NewGuid(), "Test Category", $"CAT-{Guid.NewGuid():N}".Substring(0, 15));
        return await _categoryRepository.InsertAsync(category, autoSave: true);
    }

    private async Task<Product> CreateTestProductAsync(string name = "Test Product", string code = null, decimal price = 100m)
    {
        var category = await CreateTestCategoryAsync();
        code ??= $"PRD-{Guid.NewGuid():N}".Substring(0, 15);
        var product = new Product(Guid.NewGuid(), name, code, Guid.NewGuid(), category.Id, price, "pcs", "TRY");
        return await _productRepository.InsertAsync(product, autoSave: true);
    }

    private async Task<Ingredient> CreateTestIngredientAsync(
        string name,
        string code,
        decimal unitCost,
        decimal wasteRate = 0,
        string currency = "TRY")
    {
        // Not: UnitOfMeasure.Gram gibi paylaşılan static örnekler yeniden kullanılmamalı - aynı
        // .NET nesne referansı birden fazla Ingredient'a (owned type) bağlanınca EF Core change
        // tracker'ı "key alanı değiştirilemez" hatası veriyor. Her ingredient için yeni bir
        // UnitOfMeasure örneği oluşturuluyor.
        var baseUnit = new UnitOfMeasure("g", "Gram", UnitType.Weight);
        var ingredient = new Ingredient(Guid.NewGuid(), name, code, baseUnit, unitCost, currency, wasteRate);
        return await _ingredientRepository.InsertAsync(ingredient, autoSave: true);
    }

    #endregion
}
