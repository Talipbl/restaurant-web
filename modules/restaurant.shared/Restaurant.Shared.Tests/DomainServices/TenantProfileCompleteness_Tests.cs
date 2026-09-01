using System;
using System.Collections.Generic;
using Restaurant.Shared.Enums;
using Restaurant.Shared.Onboarding;
using Shouldly;
using Xunit;

namespace Restaurant.Shared.Tests.DomainServices;

/// <summary>
/// bkz. REST-272 - tamlık kuralı iki kez yazılmış durumda: bellekte
/// <see cref="TenantProfile.CompletionPercentage"/>, veritabanı için
/// <see cref="TenantProfileCompleteness"/> ifade ağacı. Bu test ikisinin ayrışmasını yakalar;
/// olmasaydı "profili eksik kiracılar" filtresi sessizce yanlış sonuç verirdi.
/// </summary>
public class TenantProfileCompleteness_Tests
{
    private static readonly Func<TenantProfile, bool> CompleteExpression =
        TenantProfileCompleteness.Complete.Compile();

    private static Address CompleteAddress()
    {
        return new Address("Türkiye", "İstanbul", "Kadıköy", "Bahariye Cad. No:1", "34710");
    }

    private static TenantProfile Empty()
    {
        return new TenantProfile(Guid.NewGuid(), Guid.NewGuid());
    }

    private static TenantProfile WithContact()
    {
        var profile = Empty();
        profile.SetContact("Ayşe Yılmaz", "İşletme Müdürü", "ayse@example.com", "05321112233");
        return profile;
    }

    private static TenantProfile WithEverythingExcept(string skippedSection)
    {
        var profile = Empty();

        if (skippedSection != "contact")
        {
            profile.SetContact("Ayşe Yılmaz", "İşletme Müdürü", "ayse@example.com", "05321112233");
        }

        if (skippedSection != "company")
        {
            profile.SetCompany("Yıldız Restoran A.Ş.", LegalEntityType.JointStockCompany, "Kadıköy", "4840847211", null);
        }

        if (skippedSection != "address")
        {
            profile.SetBusinessAddress(CompleteAddress());
        }

        if (skippedSection != "business")
        {
            profile.SetBusiness(BusinessType.Restaurant, TenantServiceTypes.DineIn, 80, 1, EmployeeRange.SixToTen);
        }

        if (skippedSection != "billing")
        {
            profile.SetBilling("fatura@example.com", null, isEInvoiceTaxpayer: true);
        }

        return profile;
    }

    private static TenantProfile FullyComplete()
    {
        return WithEverythingExcept("none");
    }

    private static TenantProfile WithSeparateBillingAddress()
    {
        var profile = FullyComplete();
        profile.SetBilling(
            "fatura@example.com",
            new Address("Türkiye", "Ankara", "Çankaya", "Atatürk Bul. No:5", "06680"),
            isEInvoiceTaxpayer: true);
        return profile;
    }

    /// <summary>
    /// Fatura adresi YARIM doldurulmuşsa (ör. yalnızca ülke) işletme adresine geri düşülmemeli -
    /// kullanıcı bilinçli olarak farklı bir adres girmeye başlamış demektir.
    /// </summary>
    private static TenantProfile WithHalfFilledBillingAddress()
    {
        var profile = FullyComplete();
        profile.SetBilling("fatura@example.com", new Address("Türkiye", null, null, null, null), isEInvoiceTaxpayer: false);
        return profile;
    }

    public static IEnumerable<object[]> Profiles()
    {
        yield return [Empty()];
        yield return [WithContact()];
        yield return [WithEverythingExcept("contact")];
        yield return [WithEverythingExcept("company")];
        yield return [WithEverythingExcept("address")];
        yield return [WithEverythingExcept("business")];
        yield return [WithEverythingExcept("billing")];
        yield return [FullyComplete()];
        yield return [WithSeparateBillingAddress()];
        yield return [WithHalfFilledBillingAddress()];
    }

    [Theory]
    [MemberData(nameof(Profiles))]
    public void The_Expression_And_The_In_Memory_Calculation_Should_Agree(TenantProfile profile)
    {
        CompleteExpression(profile).ShouldBe(profile.CompletionPercentage == 100);
    }

    [Fact]
    public void A_Fully_Filled_Profile_Should_Be_Complete()
    {
        FullyComplete().CompletionPercentage.ShouldBe(100);
        CompleteExpression(FullyComplete()).ShouldBeTrue();
    }

    [Fact]
    public void An_Empty_Profile_Should_Not_Be_Complete()
    {
        CompleteExpression(Empty()).ShouldBeFalse();
    }
}
