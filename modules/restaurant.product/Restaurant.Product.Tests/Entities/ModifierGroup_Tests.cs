using Restaurant.Products.Entities;
using Restaurant.Products.Enums;
using Shouldly;
using System;
using Xunit;

namespace Restaurant.Products.Tests.Entities;

/// <summary>bkz. REST-183 - saf domain testleri, DB gerektirmiyor.</summary>
public class ModifierGroup_Tests
{
    [Fact]
    public void Ctor_Should_Store_Given_Fields()
    {
        var group = new ModifierGroup(
            Guid.NewGuid(), "Ekstra Malzemeler", "MG-001", isRequired: true, ModifierSelectionType.Multi, displayOrder: 2);

        group.Name.ShouldBe("Ekstra Malzemeler");
        group.Code.ShouldBe("MG-001");
        group.IsRequired.ShouldBeTrue();
        group.SelectionType.ShouldBe(ModifierSelectionType.Multi);
        group.DisplayOrder.ShouldBe(2);
        group.IsActive.ShouldBeTrue();
    }

    [Fact]
    public void Activate_Deactivate_Should_Toggle_IsActive()
    {
        var group = new ModifierGroup(Guid.NewGuid(), "Grup", "MG-002", false, ModifierSelectionType.Single);

        group.Deactivate();
        group.IsActive.ShouldBeFalse();

        group.Activate();
        group.IsActive.ShouldBeTrue();
    }

    [Fact]
    public void SetSelectionType_Should_Update_Value()
    {
        var group = new ModifierGroup(Guid.NewGuid(), "Grup", "MG-003", false, ModifierSelectionType.Single);

        group.SetSelectionType(ModifierSelectionType.Multi);

        group.SelectionType.ShouldBe(ModifierSelectionType.Multi);
    }
}
