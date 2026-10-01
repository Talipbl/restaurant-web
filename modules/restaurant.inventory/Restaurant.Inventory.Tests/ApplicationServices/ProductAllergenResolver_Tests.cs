using Restaurant.Inventory.Entities;
using Restaurant.Inventory.Services;
using Restaurant.Products.Entities;
using Restaurant.Recipes;
using Shouldly;
using System;
using System.Threading.Tasks;
using Volo.Abp.Domain.Repositories;
using Xunit;

namespace Restaurant.Inventory.Tests.ApplicationServices;

/// <summary>
/// bkz. REST-179 - ProductAllergenResolver'ın reçetesiz üründe "bilinmiyor" döndüğünü, Items'tan
/// doğrudan türetim yaptığını, stoklanan alt reçetede RECURSE ETMEDEN (bkz. REST-174/202) doğrudan
/// hedef tanımdan okuduğunu ve elle eklenen (ProductOrganizationUnit) alerjenlerin türetilen
/// "bilinmiyor" durumunda BİLE kaybolmadığını doğrular.
/// </summary>
public class ProductAllergenResolver_Tests : InventoryIntegrationTestBase
{
    private readonly ProductAllergenResolver _resolver;
    private readonly IRepository<Product, Guid> _productRepository;
    private readonly IRepository<ProductVariant, Guid> _productVariantRepository;
    private readonly IRepository<ProductOrganizationUnit, Guid> _productOrganizationUnitRepository;
    private readonly IRepository<Recipe, Guid> _recipeRepository;
    private readonly IRepository<IngredientDefinition, Guid> _definitionRepository;

    public ProductAllergenResolver_Tests()
    {
        _resolver = GetRequiredService<ProductAllergenResolver>();
        _productRepository = GetRequiredService<IRepository<Product, Guid>>();
        _productVariantRepository = GetRequiredService<IRepository<ProductVariant, Guid>>();
        _productOrganizationUnitRepository = GetRequiredService<IRepository<ProductOrganizationUnit, Guid>>();
        _recipeRepository = GetRequiredService<IRepository<Recipe, Guid>>();
        _definitionRepository = GetRequiredService<IRepository<IngredientDefinition, Guid>>();
    }

    [Fact]
    public async Task Should_Return_Unknown_When_Product_Has_No_Active_Recipe()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var branchId = Guid.NewGuid();
            var product = await CreateProductAsync();

            var result = await _resolver.ResolveAsync(product.Id, branchId);

            result.IsUnknown.ShouldBeTrue();
            result.AllergenTags.ShouldBe(AllergenType.None);
            result.Calories.ShouldBeNull();
        });
    }

    [Fact]
    public async Task Should_Derive_AllergenTags_And_Nutrition_From_Recipe_Items()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var branchId = Guid.NewGuid();
            var product = await CreateProductAsync();

            var flour = await CreateDefinitionAsync(AllergenType.Gluten, caloriesPerBaseUnit: 4m);
            var milk = await CreateDefinitionAsync(AllergenType.Milk, caloriesPerBaseUnit: 1m);

            var recipe = new Recipe(Guid.NewGuid(), product.Id, portionSize: 1, portionUnit: "pcs");
            recipe.AddItem(flour.Id, quantity: 100, unitCode: "g"); // 400 kcal
            recipe.AddItem(milk.Id, quantity: 50, unitCode: "g");   // 50 kcal
            await _recipeRepository.InsertAsync(recipe, autoSave: true);

            var result = await _resolver.ResolveAsync(product.Id, branchId);

            result.IsUnknown.ShouldBeFalse();
            result.AllergenTags.ShouldBe(AllergenType.Gluten | AllergenType.Milk);
            result.Calories.ShouldBe(450m); // (100*4 + 50*1) / PortionSize(1)
        });
    }

    /// <summary>bkz. REST-174/202 - stoklanan alt reçete (OutputIngredientDefinitionId dolu) KENDİ tanımından okunur, bileşenlerine RECURSE EDİLMEZ.</summary>
    [Fact]
    public async Task Should_Read_Stocked_SubRecipe_Directly_Without_Recursing_Into_Components()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var branchId = Guid.NewGuid();
            var product = await CreateProductAsync();

            // Ara ürünün tanımı - AllergenTags ZATEN hesaplanmış/türetilmiş gibi (job daha önce çalışmış).
            var breadDefinition = await CreateDefinitionAsync(AllergenType.Gluten, caloriesPerBaseUnit: 3m);

            // Bileşen malzemesi FARKLI bir alerjen taşıyor - eğer resolver yanlışlıkla recurse
            // ederse bu da sonuca karışır; recurse ETMEMESİ gerektiğinden karışmamalı.
            var rawFlour = await CreateDefinitionAsync(AllergenType.Sesame, caloriesPerBaseUnit: 99m);

            var breadRecipe = new Recipe(Guid.NewGuid(), null, portionSize: 100, portionUnit: "g");
            breadRecipe.SetOutputIngredientDefinition(breadDefinition.Id);
            breadRecipe.AddItem(rawFlour.Id, quantity: 100, unitCode: "g");
            await _recipeRepository.InsertAsync(breadRecipe, autoSave: true);

            var sandwichRecipe = new Recipe(Guid.NewGuid(), product.Id, portionSize: 1, portionUnit: "pcs");
            sandwichRecipe.AddSubRecipe(breadRecipe.Id, quantity: 50); // 50g ekmek
            await _recipeRepository.InsertAsync(sandwichRecipe, autoSave: true);

            var result = await _resolver.ResolveAsync(product.Id, branchId);

            result.AllergenTags.ShouldBe(AllergenType.Gluten); // Sesame YOK - recurse edilmedi
            result.Calories.ShouldBe(150m); // 50g * 3 kcal/g (breadDefinition'ın KENDİ değeri) / PortionSize(1)
        });
    }

    [Fact]
    public async Task Should_Union_Manual_Override_Even_When_Derived_Is_Unknown()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var branchId = Guid.NewGuid();
            var product = await CreateProductAsync();

            var link = new ProductOrganizationUnit(Guid.NewGuid(), product.Id, branchId);
            link.SetManualAllergenInfo(AllergenType.Peanuts, "May contain traces of nuts from shared fryer");
            await _productOrganizationUnitRepository.InsertAsync(link, autoSave: true);

            var result = await _resolver.ResolveAsync(product.Id, branchId);

            result.IsUnknown.ShouldBeTrue(); // reçete yok - türetilen kısım hâlâ bilinmiyor
            result.AllergenTags.ShouldBe(AllergenType.Peanuts); // ama elle eklenen KAYBOLMADI
            result.CrossContaminationNote.ShouldBe("May contain traces of nuts from shared fryer");
        });
    }

    #region Helpers

    /// <summary>bkz. REST-203 - dönen ProductVariant, resolver'ın/Recipe'nin/ProductOrganizationUnit'in referans aldığı asıl birim.</summary>
    private async Task<ProductVariant> CreateProductAsync()
    {
        var product = new Product(
            Guid.NewGuid(),
            $"Product-{Guid.NewGuid():N}",
            $"PRD-{Guid.NewGuid():N}".Substring(0, 15),
            Guid.NewGuid());
        await _productRepository.InsertAsync(product, autoSave: true);

        var variant = new ProductVariant(
            Guid.NewGuid(), product.Id, name: null,
            $"VAR-{Guid.NewGuid():N}".Substring(0, 15),
            price: 10m, unit: "pcs", currency: "TRY", isDefault: true);
        return await _productVariantRepository.InsertAsync(variant, autoSave: true);
    }

    private async Task<IngredientDefinition> CreateDefinitionAsync(AllergenType allergenTags, decimal? caloriesPerBaseUnit = null)
    {
        var baseUnit = new UnitOfMeasure("g", "Gram", UnitType.Weight);
        var definition = new IngredientDefinition(
            Guid.NewGuid(),
            $"Ingredient-{Guid.NewGuid():N}",
            $"ING-{Guid.NewGuid():N}".Substring(0, 15),
            baseUnit);
        definition.SetAllergenInfo(allergenTags, caloriesPerBaseUnit, null, null, null);
        return await _definitionRepository.InsertAsync(definition, autoSave: true);
    }

    #endregion
}
