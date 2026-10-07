using Restaurant.Products.Entities;
using Shouldly;
using System;
using System.Collections.Generic;
using Xunit;

namespace Restaurant.Products.Tests.Entities;

/// <summary>
/// ModifierOption BAĞIMSIZ bir aggregate'tir (ModifierGroupId FK'sı ile, ProductVariantPrice İLE
/// AYNI desen) - saf domain testleri. ExtraCharge/IsActive burada değil, şubeye özeldir
/// (bkz. ModifierOptionOrganizationUnit_Tests).
/// </summary>
public class ModifierOption_Tests
{
    [Fact]
    public void Ctor_Should_Store_Given_Fields()
    {
        var groupId = Guid.NewGuid();
        var option = new ModifierOption(Guid.NewGuid(), groupId, "Ekstra Peynir", displayOrder: 1);

        option.ModifierGroupId.ShouldBe(groupId);
        option.Name.ShouldBe("Ekstra Peynir");
        option.DisplayOrder.ShouldBe(1);
        option.IngredientDeltas.ShouldBeEmpty();
    }

    [Fact]
    public void Ctor_Should_Store_IngredientDeltas()
    {
        var ingredientId = Guid.NewGuid();
        var option = new ModifierOption(Guid.NewGuid(), Guid.NewGuid(), "Ekstra Peynir", ingredientDeltas: new[]
        {
            new ModifierIngredientDelta(ingredientId, 0.05m, "kg")
        });

        option.IngredientDeltas.Count.ShouldBe(1);
        option.IngredientDeltas[0].IngredientDefinitionId.ShouldBe(ingredientId);
        option.IngredientDeltas[0].DeltaQuantity.ShouldBe(0.05m);
    }

    [Fact]
    public void SetIngredientDeltas_Should_Replace_Existing_Deltas()
    {
        var option = new ModifierOption(Guid.NewGuid(), Guid.NewGuid(), "Ekstra Peynir", ingredientDeltas: new[]
        {
            new ModifierIngredientDelta(Guid.NewGuid(), 0.05m, "kg")
        });
        var newIngredientId = Guid.NewGuid();

        option.SetIngredientDeltas(new List<ModifierIngredientDelta>
        {
            new(newIngredientId, 0.1m, "kg")
        });

        option.IngredientDeltas.Count.ShouldBe(1);
        option.IngredientDeltas[0].IngredientDefinitionId.ShouldBe(newIngredientId);
    }
}
