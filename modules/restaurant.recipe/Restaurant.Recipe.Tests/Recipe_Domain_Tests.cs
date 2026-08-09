using System;
using System.Collections.Generic;
using Shouldly;
using Volo.Abp;
using Xunit;

namespace Restaurant.Recipes.Tests;

/// <summary>
/// Recipe entity üzerinde saf domain-seviyesi testler (DB gerekmez).
/// </summary>
public class Recipe_Domain_Tests
{
    /// <summary>
    /// bkz. REST-174: Recipe.SubRecipes artık gerçek bir owned koleksiyon (eski JSON string
    /// implementasyonunda "Subrecipes is null" her zaman false olduğundan IsSubRecipe girdiden
    /// bağımsız her zaman false dönüyordu).
    /// </summary>
    [Fact]
    public void IsSubRecipe_Should_Distinguish_Between_Recipes_With_And_Without_Subrecipes()
    {
        var withoutSubrecipes = new Recipe(Guid.NewGuid(), Guid.NewGuid());

        var withSubrecipes = new Recipe(Guid.NewGuid(), Guid.NewGuid());
        withSubrecipes.AddSubRecipe(Guid.NewGuid(), quantity: 1, isStockTracked: false, ingredientDefinitionId: null, unitCode: null);

        withoutSubrecipes.IsSubRecipe.ShouldNotBe(withSubrecipes.IsSubRecipe);
    }

    /// <summary>REST-174 madde 3: bir reçete kendisini alt reçete olarak referans veremez.</summary>
    [Fact]
    public void AddSubRecipe_Should_Reject_Self_Reference()
    {
        var recipe = new Recipe(Guid.NewGuid(), Guid.NewGuid());

        var exception = Should.Throw<BusinessException>(() =>
            recipe.AddSubRecipe(recipe.Id, quantity: 1, isStockTracked: false, ingredientDefinitionId: null, unitCode: null));

        exception.Code.ShouldBe("Recipe:CircularSubRecipeReference");
    }

    /// <summary>Aynı alt reçete aynı üst reçetede birden fazla kez eklenemez.</summary>
    [Fact]
    public void AddSubRecipe_Should_Reject_Duplicate_SubRecipeId()
    {
        var recipe = new Recipe(Guid.NewGuid(), Guid.NewGuid());
        var subRecipeId = Guid.NewGuid();

        recipe.AddSubRecipe(subRecipeId, quantity: 1, isStockTracked: false, ingredientDefinitionId: null, unitCode: null);

        var exception = Should.Throw<BusinessException>(() =>
            recipe.AddSubRecipe(subRecipeId, quantity: 2, isStockTracked: false, ingredientDefinitionId: null, unitCode: null));

        exception.Code.ShouldBe("Recipe:DuplicateSubrecipes");
    }

    /// <summary>Stoklanan bir alt reçete için IngredientDefinitionId/UnitCode zorunludur.</summary>
    [Fact]
    public void AddSubRecipe_Should_Require_IngredientDefinition_And_UnitCode_When_StockTracked()
    {
        var recipe = new Recipe(Guid.NewGuid(), Guid.NewGuid());

        var missingDefinition = Should.Throw<BusinessException>(() =>
            recipe.AddSubRecipe(Guid.NewGuid(), quantity: 1, isStockTracked: true, ingredientDefinitionId: null, unitCode: "kg"));
        missingDefinition.Code.ShouldBe("Recipe:StockTrackedSubRecipeRequiresIngredientDefinition");

        var missingUnit = Should.Throw<BusinessException>(() =>
            recipe.AddSubRecipe(Guid.NewGuid(), quantity: 1, isStockTracked: true, ingredientDefinitionId: Guid.NewGuid(), unitCode: null));
        missingUnit.Code.ShouldBe("Recipe:StockTrackedSubRecipeRequiresUnitCode");
    }

    /// <summary>Phantom (stoklanmayan) bir alt reçetede ara ürün/birim BELİRTİLEMEZ.</summary>
    [Fact]
    public void AddSubRecipe_Should_Reject_IngredientDefinition_When_Not_StockTracked()
    {
        var recipe = new Recipe(Guid.NewGuid(), Guid.NewGuid());

        var exception = Should.Throw<BusinessException>(() =>
            recipe.AddSubRecipe(Guid.NewGuid(), quantity: 1, isStockTracked: false, ingredientDefinitionId: Guid.NewGuid(), unitCode: null));

        exception.Code.ShouldBe("Recipe:PhantomSubRecipeCannotHaveIngredientDefinition");
    }
}
