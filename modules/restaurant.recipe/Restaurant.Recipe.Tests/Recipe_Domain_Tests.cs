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
        withSubrecipes.AddSubRecipe(Guid.NewGuid(), quantity: 1);

        withoutSubrecipes.IsSubRecipe.ShouldNotBe(withSubrecipes.IsSubRecipe);
    }

    /// <summary>REST-174 madde 3: bir reçete kendisini alt reçete olarak referans veremez.</summary>
    [Fact]
    public void AddSubRecipe_Should_Reject_Self_Reference()
    {
        var recipe = new Recipe(Guid.NewGuid(), Guid.NewGuid());

        var exception = Should.Throw<BusinessException>(() =>
            recipe.AddSubRecipe(recipe.Id, quantity: 1));

        exception.Code.ShouldBe("Recipe:CircularSubRecipeReference");
    }

    /// <summary>Aynı alt reçete aynı üst reçetede birden fazla kez eklenemez.</summary>
    [Fact]
    public void AddSubRecipe_Should_Reject_Duplicate_SubRecipeId()
    {
        var recipe = new Recipe(Guid.NewGuid(), Guid.NewGuid());
        var subRecipeId = Guid.NewGuid();

        recipe.AddSubRecipe(subRecipeId, quantity: 1);

        var exception = Should.Throw<BusinessException>(() =>
            recipe.AddSubRecipe(subRecipeId, quantity: 2));

        exception.Code.ShouldBe("Recipe:DuplicateSubrecipes");
    }

    /// <summary>
    /// bkz. REST-202: bir reçetenin çıktısı en fazla bir türden olabilir - hem satılan bir ürün
    /// hem stoklanan bir ara ürün OLAMAZ. OutputProductVariantId constructor'da set edildikten sonra
    /// SetOutputIngredientDefinition çağrısı bunu reddetmeli.
    /// </summary>
    [Fact]
    public void SetOutputIngredientDefinition_Should_Reject_When_Recipe_Already_Has_OutputProductId()
    {
        var recipe = new Recipe(Guid.NewGuid(), outputProductVariantId: Guid.NewGuid());

        var exception = Should.Throw<BusinessException>(() =>
            recipe.SetOutputIngredientDefinition(Guid.NewGuid()));

        exception.Code.ShouldBe("Recipe:RecipeCannotHaveBothOutputs");
    }

    /// <summary>Çıktısı olmayan (null OutputProductVariantId) bir reçeteye OutputIngredientDefinitionId serbestçe atanabilmeli.</summary>
    [Fact]
    public void SetOutputIngredientDefinition_Should_Succeed_When_Recipe_Has_No_OutputProductId()
    {
        var recipe = new Recipe(Guid.NewGuid(), outputProductVariantId: null);
        var ingredientDefinitionId = Guid.NewGuid();

        recipe.SetOutputIngredientDefinition(ingredientDefinitionId);

        recipe.OutputIngredientDefinitionId.ShouldBe(ingredientDefinitionId);
    }

    /// <summary>Bir reçete hiçbir çıktıya sahip olmadan (phantom demet) oluşturulabilmeli - yalnızca alt reçete olarak kullanılır.</summary>
    [Fact]
    public void Recipe_Can_Be_Created_Without_Any_Output()
    {
        var recipe = new Recipe(Guid.NewGuid(), outputProductVariantId: null);

        recipe.OutputProductVariantId.ShouldBeNull();
        recipe.OutputIngredientDefinitionId.ShouldBeNull();
    }
}
