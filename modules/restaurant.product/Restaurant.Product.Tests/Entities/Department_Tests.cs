using System;
using Restaurant.Products.Entities;
using Shouldly;
using Xunit;

namespace Restaurant.Products.Tests.Entities;

/// <summary>bkz. REST-218 - Department entity'sinin yapısal kurallarını (DB gerektirmeden) doğrular.</summary>
public class Department_Tests
{
    [Fact]
    public void Constructor_Should_Set_Defaults()
    {
        var ouId = Guid.NewGuid();

        var department = new Department(Guid.NewGuid(), ouId, "Bar");

        department.OrganizationUnitId.ShouldBe(ouId);
        department.Name.ShouldBe("Bar");
        department.IsActive.ShouldBeTrue();
        department.DisplayOrder.ShouldBe(0);
    }

    [Fact]
    public void SetName_Should_Throw_When_Blank()
    {
        var department = new Department(Guid.NewGuid(), Guid.NewGuid(), "Mutfak");

        Should.Throw<Exception>(() => department.SetName("  "));
    }

    [Fact]
    public void Activate_Deactivate_Should_Toggle_IsActive()
    {
        var department = new Department(Guid.NewGuid(), Guid.NewGuid(), "Tatlı");

        department.Deactivate();
        department.IsActive.ShouldBeFalse();

        department.Activate();
        department.IsActive.ShouldBeTrue();
    }
}
