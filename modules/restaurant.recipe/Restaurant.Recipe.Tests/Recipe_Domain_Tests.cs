using System;
using System.Collections.Generic;
using Shouldly;
using Xunit;

namespace Restaurant.Recipes.Tests;

/// <summary>
/// Recipe entity üzerinde saf domain-seviyesi testler (DB gerekmez).
/// </summary>
public class Recipe_Domain_Tests
{
    /// <summary>
    /// Recipe.cs: "public bool IsSubRecipe => Subrecipes is null && !Subrecipes.Any();"
    /// Subrecipes bir string ve constructor'larda hep string.Empty ile başlatılıyor, ASLA null
    /// olmuyor. "Subrecipes is null" her zaman false olduğundan (&& kısa devre yapar) IsSubRecipe
    /// GİRDİDEN BAĞIMSIZ olarak her zaman false döner - subrecipe eklensin ya da eklenmesin.
    /// Bu test şu anki kodda BAŞARISIZ olması beklenir.
    /// </summary>
    [Fact]
    public void IsSubRecipe_Should_Distinguish_Between_Recipes_With_And_Without_Subrecipes()
    {
        var withoutSubrecipes = new Recipe(Guid.NewGuid(), Guid.NewGuid());

        var withSubrecipes = new Recipe(Guid.NewGuid(), Guid.NewGuid());
        withSubrecipes.SetSubRecipes(new List<Guid> { Guid.NewGuid() });

        withoutSubrecipes.IsSubRecipe.ShouldNotBe(withSubrecipes.IsSubRecipe);
    }
}
