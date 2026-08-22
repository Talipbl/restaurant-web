using Restaurant.Products.Entities;
using Restaurant.Products.Enums;
using Restaurant.Shared.Enums;
using Shouldly;
using System;
using System.Collections.Generic;
using Volo.Abp.Guids;
using Xunit;

namespace Restaurant.Products.Tests.Entities;

/// <summary>bkz. REST-184 - zaman/gün/şube/kanal bazlı ürün gruplandırması - saf domain testleri.</summary>
public class Menu_Tests
{
    [Fact]
    public void Ctor_Should_Store_Given_Fields_And_Default_To_AllDays()
    {
        var menu = new Menu(Guid.NewGuid(), "Öğle Menüsü", "MENU-LUNCH", displayOrder: 1);

        menu.Name.ShouldBe("Öğle Menüsü");
        menu.Code.ShouldBe("MENU-LUNCH");
        menu.DisplayOrder.ShouldBe(1);
        menu.IsActive.ShouldBeTrue();
        menu.ApplicableDays.ShouldBe(MenuDaysOfWeek.All);
        menu.StartTime.ShouldBeNull();
        menu.EndTime.ShouldBeNull();
        menu.IsTenantWide.ShouldBeTrue();
        menu.AppliesToAllChannels.ShouldBeTrue();
    }

    [Fact]
    public void SetSchedule_Should_Reject_Only_One_Of_Start_End_Being_Set()
    {
        var menu = new Menu(Guid.NewGuid(), "Menu", "MENU-1");

        Should.Throw<ArgumentException>(() => menu.SetSchedule(new TimeOnly(11, 0), null, MenuDaysOfWeek.All));
        Should.Throw<ArgumentException>(() => menu.SetSchedule(null, new TimeOnly(16, 0), MenuDaysOfWeek.All));
    }

    [Fact]
    public void SetOrganizationUnits_Should_Replace_And_Toggle_IsTenantWide()
    {
        var menu = new Menu(Guid.NewGuid(), "Menu", "MENU-1");
        var ou1 = Guid.NewGuid();
        var ou2 = Guid.NewGuid();

        menu.SetOrganizationUnits(new List<Guid> { ou1, ou2 }, SimpleGuidGenerator.Instance);

        menu.IsTenantWide.ShouldBeFalse();
        menu.IsAvailableIn(ou1).ShouldBeTrue();
        menu.IsAvailableIn(Guid.NewGuid()).ShouldBeFalse();

        menu.SetOrganizationUnits(new List<Guid>(), SimpleGuidGenerator.Instance);

        menu.IsTenantWide.ShouldBeTrue();
        menu.IsAvailableIn(Guid.NewGuid()).ShouldBeTrue();
    }

    [Fact]
    public void SetSalesChannels_Should_Replace_And_Toggle_AppliesToAllChannels()
    {
        var menu = new Menu(Guid.NewGuid(), "Menu", "MENU-1");

        menu.SetSalesChannels(new[] { SalesChannel.InStore });

        menu.AppliesToAllChannels.ShouldBeFalse();
        menu.IsAvailableForChannel(SalesChannel.InStore).ShouldBeTrue();
        menu.IsAvailableForChannel(SalesChannel.OnlinePlatform).ShouldBeFalse();

        menu.SetSalesChannels(new List<SalesChannel>());

        menu.AppliesToAllChannels.ShouldBeTrue();
        menu.IsAvailableForChannel(SalesChannel.OnlinePlatform).ShouldBeTrue();
    }

    [Fact]
    public void IsValidAt_Should_Reject_Wrong_Day()
    {
        var menu = new Menu(Guid.NewGuid(), "Hafta İçi Menüsü", "MENU-WEEKDAY");
        menu.SetSchedule(null, null, MenuDaysOfWeek.Monday | MenuDaysOfWeek.Tuesday);

        // Gerçek takvime bağımlı olmamak için gün DayOfWeek'ten hesaplanır - hardcoded bir
        // tarihin "Pazartesi" olduğunu varsaymak yerine.
        var monday = FindNextDate(DayOfWeek.Monday);
        var wednesday = FindNextDate(DayOfWeek.Wednesday);

        menu.IsValidAt(monday).ShouldBeTrue();
        menu.IsValidAt(wednesday).ShouldBeFalse();
    }

    private static DateTime FindNextDate(DayOfWeek dayOfWeek)
    {
        var date = new DateTime(2026, 1, 1);
        while (date.DayOfWeek != dayOfWeek)
        {
            date = date.AddDays(1);
        }
        return date;
    }

    [Fact]
    public void IsValidAt_Should_Return_True_When_No_Time_Restriction()
    {
        var menu = new Menu(Guid.NewGuid(), "Gün Boyu Menü", "MENU-ALLDAY");

        menu.IsValidAt(new DateTime(2026, 8, 17, 3, 0, 0)).ShouldBeTrue();
        menu.IsValidAt(new DateTime(2026, 8, 17, 23, 0, 0)).ShouldBeTrue();
    }

    [Fact]
    public void IsValidAt_Should_Respect_Normal_Time_Window()
    {
        var menu = new Menu(Guid.NewGuid(), "Öğle Menüsü", "MENU-LUNCH");
        menu.SetSchedule(new TimeOnly(11, 0), new TimeOnly(16, 0), MenuDaysOfWeek.All);

        menu.IsValidAt(new DateTime(2026, 8, 17, 12, 0, 0)).ShouldBeTrue();
        menu.IsValidAt(new DateTime(2026, 8, 17, 10, 59, 0)).ShouldBeFalse();
        menu.IsValidAt(new DateTime(2026, 8, 17, 16, 0, 1)).ShouldBeFalse();
    }

    [Fact]
    public void IsValidAt_Should_Handle_Overnight_Window()
    {
        var menu = new Menu(Guid.NewGuid(), "Gece Menüsü", "MENU-NIGHT");
        menu.SetSchedule(new TimeOnly(22, 0), new TimeOnly(2, 0), MenuDaysOfWeek.All);

        menu.IsValidAt(new DateTime(2026, 8, 17, 23, 0, 0)).ShouldBeTrue();
        menu.IsValidAt(new DateTime(2026, 8, 17, 1, 0, 0)).ShouldBeTrue();
        menu.IsValidAt(new DateTime(2026, 8, 17, 12, 0, 0)).ShouldBeFalse();
    }
}
