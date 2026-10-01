using Restaurant.Products.Entities;
using Restaurant.Products.Enums;
using Restaurant.Shared.Enums;
using Shouldly;
using System;
using System.Collections.Generic;
using Volo.Abp;
using Volo.Abp.Guids;
using Xunit;

namespace Restaurant.Products.Tests.Entities;

/// <summary>bkz. REST-185 - zaman/gün/tarih-aralığı/ürün/varyant/kategori/menü/şube/kanal bazlı indirim kampanyası - saf domain testleri.</summary>
public class Campaign_Tests
{
    private static Campaign CreateCampaign(CampaignDiscountType discountType = CampaignDiscountType.Percentage, decimal discountValue = 10m)
    {
        return new Campaign(Guid.NewGuid(), "Öğle Kampanyası", "CAMP-LUNCH", discountType, discountValue, displayOrder: 1);
    }

    [Fact]
    public void Ctor_Should_Store_Given_Fields_And_Default_To_AllDays_And_Unrestricted_Scope()
    {
        var campaign = CreateCampaign(CampaignDiscountType.Percentage, 15m);

        campaign.Name.ShouldBe("Öğle Kampanyası");
        campaign.Code.ShouldBe("CAMP-LUNCH");
        campaign.DisplayOrder.ShouldBe(1);
        campaign.IsActive.ShouldBeTrue();
        campaign.DiscountType.ShouldBe(CampaignDiscountType.Percentage);
        campaign.DiscountValue.ShouldBe(15m);
        campaign.ApplicableDays.ShouldBe(MenuDaysOfWeek.All);
        campaign.StartTime.ShouldBeNull();
        campaign.EndTime.ShouldBeNull();
        campaign.ValidFrom.ShouldBeNull();
        campaign.ValidTo.ShouldBeNull();
        campaign.IsTenantWide.ShouldBeTrue();
        campaign.AppliesToAllChannels.ShouldBeTrue();
        campaign.IsApplicableToVariant(Guid.NewGuid(), Guid.NewGuid(), Array.Empty<Guid>()).ShouldBeTrue();
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-5)]
    [InlineData(101)]
    public void SetDiscount_Should_Reject_Invalid_Percentage_Value(decimal invalidValue)
    {
        var campaign = CreateCampaign();

        Should.Throw<BusinessException>(() => campaign.SetDiscount(CampaignDiscountType.Percentage, invalidValue));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void SetDiscount_Should_Reject_Invalid_FixedAmount_Value(decimal invalidValue)
    {
        var campaign = CreateCampaign();

        Should.Throw<BusinessException>(() => campaign.SetDiscount(CampaignDiscountType.FixedAmount, invalidValue));
    }

    [Fact]
    public void SetDiscount_Should_Accept_Valid_Values_For_Both_Types()
    {
        var campaign = CreateCampaign();

        campaign.SetDiscount(CampaignDiscountType.Percentage, 100m);
        campaign.DiscountValue.ShouldBe(100m);

        campaign.SetDiscount(CampaignDiscountType.FixedAmount, 50m);
        campaign.DiscountType.ShouldBe(CampaignDiscountType.FixedAmount);
        campaign.DiscountValue.ShouldBe(50m);
    }

    [Fact]
    public void SetSchedule_Should_Reject_Only_One_Of_Start_End_Being_Set()
    {
        var campaign = CreateCampaign();

        Should.Throw<ArgumentException>(() => campaign.SetSchedule(new TimeOnly(11, 0), null, MenuDaysOfWeek.All, null, null));
        Should.Throw<ArgumentException>(() => campaign.SetSchedule(null, new TimeOnly(16, 0), MenuDaysOfWeek.All, null, null));
    }

    [Fact]
    public void SetSchedule_Should_Reject_ValidTo_Before_ValidFrom()
    {
        var campaign = CreateCampaign();

        Should.Throw<BusinessException>(() => campaign.SetSchedule(
            null, null, MenuDaysOfWeek.All,
            new DateTime(2026, 8, 20), new DateTime(2026, 8, 10)));
    }

    [Fact]
    public void SetSchedule_Should_Accept_One_Sided_Date_Range()
    {
        var campaign = CreateCampaign();

        campaign.SetSchedule(null, null, MenuDaysOfWeek.All, new DateTime(2026, 8, 1), null);
        campaign.ValidFrom.ShouldBe(new DateTime(2026, 8, 1));
        campaign.ValidTo.ShouldBeNull();

        campaign.SetSchedule(null, null, MenuDaysOfWeek.All, null, new DateTime(2026, 8, 31));
        campaign.ValidFrom.ShouldBeNull();
        campaign.ValidTo.ShouldBe(new DateTime(2026, 8, 31));
    }

    [Fact]
    public void SetOrganizationUnits_Should_Replace_And_Toggle_IsTenantWide()
    {
        var campaign = CreateCampaign();
        var ou1 = Guid.NewGuid();
        var ou2 = Guid.NewGuid();

        campaign.SetOrganizationUnits(new List<Guid> { ou1, ou2 }, SimpleGuidGenerator.Instance);

        campaign.IsTenantWide.ShouldBeFalse();
        campaign.IsAvailableIn(ou1).ShouldBeTrue();
        campaign.IsAvailableIn(Guid.NewGuid()).ShouldBeFalse();

        campaign.SetOrganizationUnits(new List<Guid>(), SimpleGuidGenerator.Instance);

        campaign.IsTenantWide.ShouldBeTrue();
        campaign.IsAvailableIn(Guid.NewGuid()).ShouldBeTrue();
    }

    [Fact]
    public void SetSalesChannels_Should_Replace_And_Toggle_AppliesToAllChannels()
    {
        var campaign = CreateCampaign();

        campaign.SetSalesChannels(new[] { SalesChannel.InStore });

        campaign.AppliesToAllChannels.ShouldBeFalse();
        campaign.IsAvailableForChannel(SalesChannel.InStore).ShouldBeTrue();
        campaign.IsAvailableForChannel(SalesChannel.OnlinePlatform).ShouldBeFalse();

        campaign.SetSalesChannels(new List<SalesChannel>());

        campaign.AppliesToAllChannels.ShouldBeTrue();
        campaign.IsAvailableForChannel(SalesChannel.OnlinePlatform).ShouldBeTrue();
    }

    [Fact]
    public void SetProductVariants_Should_Replace_List()
    {
        var campaign = CreateCampaign();
        var v1 = Guid.NewGuid();
        var v2 = Guid.NewGuid();

        campaign.SetProductVariants(new List<Guid> { v1, v2 }, SimpleGuidGenerator.Instance);
        campaign.ProductVariantIds.ShouldBe(new[] { v1, v2 }, ignoreOrder: true);

        campaign.SetProductVariants(new List<Guid> { v1 }, SimpleGuidGenerator.Instance);
        campaign.ProductVariantIds.ShouldBe(new[] { v1 });
    }

    [Fact]
    public void SetCategories_Should_Replace_List()
    {
        var campaign = CreateCampaign();
        var c1 = Guid.NewGuid();
        var c2 = Guid.NewGuid();

        campaign.SetCategories(new List<Guid> { c1, c2 }, SimpleGuidGenerator.Instance);
        campaign.CategoryIds.ShouldBe(new[] { c1, c2 }, ignoreOrder: true);

        campaign.SetCategories(new List<Guid>(), SimpleGuidGenerator.Instance);
        campaign.CategoryIds.ShouldBeEmpty();
    }

    [Fact]
    public void SetMenus_Should_Replace_List()
    {
        var campaign = CreateCampaign();
        var m1 = Guid.NewGuid();

        campaign.SetMenus(new List<Guid> { m1 }, SimpleGuidGenerator.Instance);
        campaign.MenuIds.ShouldBe(new[] { m1 });

        campaign.SetMenus(new List<Guid>(), SimpleGuidGenerator.Instance);
        campaign.MenuIds.ShouldBeEmpty();
    }

    [Fact]
    public void IsApplicableToVariant_Should_Match_By_Variant_Or_Category_Or_Menu_Union()
    {
        var campaign = CreateCampaign();
        var targetVariant = Guid.NewGuid();
        var targetCategory = Guid.NewGuid();
        var targetMenu = Guid.NewGuid();

        campaign.SetProductVariants(new List<Guid> { targetVariant }, SimpleGuidGenerator.Instance);
        campaign.SetCategories(new List<Guid> { targetCategory }, SimpleGuidGenerator.Instance);
        campaign.SetMenus(new List<Guid> { targetMenu }, SimpleGuidGenerator.Instance);

        // Doğrudan varyant eşleşmesi.
        campaign.IsApplicableToVariant(targetVariant, Guid.NewGuid(), Array.Empty<Guid>()).ShouldBeTrue();
        // Kategori eşleşmesi.
        campaign.IsApplicableToVariant(Guid.NewGuid(), targetCategory, Array.Empty<Guid>()).ShouldBeTrue();
        // Menü eşleşmesi (variantMenuIds parametresi üzerinden).
        campaign.IsApplicableToVariant(Guid.NewGuid(), Guid.NewGuid(), new[] { targetMenu }).ShouldBeTrue();
        // Hiçbiri eşleşmiyor.
        campaign.IsApplicableToVariant(Guid.NewGuid(), Guid.NewGuid(), Array.Empty<Guid>()).ShouldBeFalse();
    }

    [Fact]
    public void IsValidAt_Should_Reject_Wrong_Day()
    {
        var campaign = CreateCampaign();
        campaign.SetSchedule(null, null, MenuDaysOfWeek.Monday | MenuDaysOfWeek.Tuesday, null, null);

        var monday = FindNextDate(DayOfWeek.Monday);
        var wednesday = FindNextDate(DayOfWeek.Wednesday);

        campaign.IsValidAt(monday).ShouldBeTrue();
        campaign.IsValidAt(wednesday).ShouldBeFalse();
    }

    [Fact]
    public void IsValidAt_Should_Respect_Normal_Time_Window()
    {
        var campaign = CreateCampaign();
        campaign.SetSchedule(new TimeOnly(11, 0), new TimeOnly(16, 0), MenuDaysOfWeek.All, null, null);

        campaign.IsValidAt(new DateTime(2026, 8, 17, 12, 0, 0)).ShouldBeTrue();
        campaign.IsValidAt(new DateTime(2026, 8, 17, 10, 59, 0)).ShouldBeFalse();
        campaign.IsValidAt(new DateTime(2026, 8, 17, 16, 0, 1)).ShouldBeFalse();
    }

    [Fact]
    public void IsValidAt_Should_Handle_Overnight_Window()
    {
        var campaign = CreateCampaign();
        campaign.SetSchedule(new TimeOnly(22, 0), new TimeOnly(2, 0), MenuDaysOfWeek.All, null, null);

        campaign.IsValidAt(new DateTime(2026, 8, 17, 23, 0, 0)).ShouldBeTrue();
        campaign.IsValidAt(new DateTime(2026, 8, 17, 1, 0, 0)).ShouldBeTrue();
        campaign.IsValidAt(new DateTime(2026, 8, 17, 12, 0, 0)).ShouldBeFalse();
    }

    [Fact]
    public void IsValidAt_Should_Respect_Date_Range()
    {
        var campaign = CreateCampaign();
        campaign.SetSchedule(null, null, MenuDaysOfWeek.All, new DateTime(2026, 8, 10), new DateTime(2026, 8, 20));

        campaign.IsValidAt(new DateTime(2026, 8, 9, 12, 0, 0)).ShouldBeFalse();
        campaign.IsValidAt(new DateTime(2026, 8, 10, 0, 0, 0)).ShouldBeTrue();
        campaign.IsValidAt(new DateTime(2026, 8, 20, 23, 59, 0)).ShouldBeTrue();
        campaign.IsValidAt(new DateTime(2026, 8, 21, 0, 0, 0)).ShouldBeFalse();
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
}
