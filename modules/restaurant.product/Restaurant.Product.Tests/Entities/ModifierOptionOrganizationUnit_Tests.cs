using Restaurant.Products.Entities;
using Shouldly;
using System;
using Xunit;

namespace Restaurant.Products.Tests.Entities;

/// <summary>bkz. REST-183b - bir ModifierOption'ın şubeye özel satış uygunluğu/fiyatı - saf domain testleri.</summary>
public class ModifierOptionOrganizationUnit_Tests
{
    [Fact]
    public void Ctor_Should_Store_Given_Fields_And_Default_To_Disabled()
    {
        var optionId = Guid.NewGuid();
        var ouId = Guid.NewGuid();
        var branchSetting = new ModifierOptionOrganizationUnit(Guid.NewGuid(), optionId, ouId);

        branchSetting.ModifierOptionId.ShouldBe(optionId);
        branchSetting.OrganizationUnitId.ShouldBe(ouId);
        branchSetting.IsAvailableForSale.ShouldBeFalse();
        branchSetting.ExtraCharge.ShouldBe(0m);
    }

    [Fact]
    public void SetExtraCharge_Should_Reject_Negative_Value()
    {
        var branchSetting = new ModifierOptionOrganizationUnit(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());

        Should.Throw<ArgumentException>(() => branchSetting.SetExtraCharge(-1m));
    }

    [Fact]
    public void Enable_Disable_Should_Toggle_IsAvailableForSale()
    {
        var branchSetting = new ModifierOptionOrganizationUnit(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());

        branchSetting.Enable();
        branchSetting.IsAvailableForSale.ShouldBeTrue();

        branchSetting.Disable();
        branchSetting.IsAvailableForSale.ShouldBeFalse();
    }
}
