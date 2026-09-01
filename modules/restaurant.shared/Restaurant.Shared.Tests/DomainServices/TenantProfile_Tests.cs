using System;
using Restaurant.Shared.Enums;
using Restaurant.Shared.Onboarding;
using Shouldly;
using Volo.Abp;
using Xunit;

namespace Restaurant.Shared.Tests.DomainServices;

/// <summary>
/// bkz. REST-271 - entity'nin doğrulama, normalizasyon ve tamamlanma yüzdesi davranışı.
/// Veritabanına ihtiyaç duymaz: kurallar entity'nin setter'larında yaşıyor, hiçbir çağrı yolu
/// onları atlayamıyor.
/// </summary>
public class TenantProfile_Tests
{
    private static TenantProfile CreateProfile()
    {
        return new TenantProfile(Guid.NewGuid(), Guid.NewGuid());
    }

    private static Address CompleteAddress()
    {
        return new Address("Türkiye", "İstanbul", "Kadıköy", "Bahariye Cad. No:1", "34710");
    }

    [Fact]
    public void Two_Addresses_With_The_Same_Values_Should_Be_Equal()
    {
        var first = CompleteAddress();
        var second = CompleteAddress();

        first.Equals(second).ShouldBeTrue();
        (first == second).ShouldBeTrue();
    }

    /* ---------------- Telefon normalizasyonu ---------------- */

    [Theory]
    [InlineData("0532 111 22 33")]
    [InlineData("(0532) 111-22-33")]
    [InlineData("+90 532 111 22 33")]
    [InlineData("0090 532 111 22 33")]
    [InlineData("905321112233")]
    [InlineData("5321112233")]
    public void SetContact_Should_Store_Phone_In_E164_Regardless_Of_Input_Format(string input)
    {
        var profile = CreateProfile();

        profile.SetContact("Ayşe Yılmaz", "İşletme Müdürü", "ayse@example.com", input);

        profile.ContactPhone.ShouldBe("+905321112233");
    }

    [Theory]
    [InlineData("123")]
    [InlineData("abc")]
    [InlineData("+9053211122334455667788")]
    public void SetContact_Should_Reject_An_Unusable_Phone(string input)
    {
        var profile = CreateProfile();

        var exception = Assert.Throws<BusinessException>(() =>
            profile.SetContact("Ayşe Yılmaz", null, "ayse@example.com", input));

        exception.Code.ShouldBe(SharedErrorCodes.TenantProfileInvalidPhone);
    }

    [Fact]
    public void SetContact_Should_Reject_An_Invalid_Email()
    {
        var profile = CreateProfile();

        var exception = Assert.Throws<BusinessException>(() =>
            profile.SetContact("Ayşe Yılmaz", null, "not-an-email", "05321112233"));

        exception.Code.ShouldBe(SharedErrorCodes.TenantProfileInvalidContactEmail);
    }

    /* ---------------- Vergi kimliği ---------------- */

    [Fact]
    public void SetCompany_Should_Accept_A_Valid_Vkn_For_A_Legal_Entity()
    {
        var profile = CreateProfile();

        profile.SetCompany("Yıldız Restoran A.Ş.", LegalEntityType.JointStockCompany, "Kadıköy", "4840847211", null);

        profile.TaxNumber.ShouldBe("4840847211");
    }

    [Fact]
    public void SetCompany_Should_Reject_A_Vkn_That_Fails_The_Check_Digit()
    {
        var profile = CreateProfile();

        var exception = Assert.Throws<BusinessException>(() =>
            profile.SetCompany("Yıldız Restoran A.Ş.", LegalEntityType.JointStockCompany, "Kadıköy", "4840847212", null));

        exception.Code.ShouldBe(SharedErrorCodes.TenantProfileInvalidTaxNumber);
    }

    [Fact]
    public void SetCompany_Should_Accept_A_Valid_Tckn_For_A_Sole_Proprietorship()
    {
        var profile = CreateProfile();

        profile.SetCompany("Ayşe Yılmaz", LegalEntityType.SoleProprietorship, "Kadıköy", "12345678950", null);

        profile.TaxNumber.ShouldBe("12345678950");
    }

    [Fact]
    public void SetCompany_Should_Reject_A_Tckn_That_Fails_The_Check_Digits()
    {
        var profile = CreateProfile();

        var exception = Assert.Throws<BusinessException>(() =>
            profile.SetCompany("Ayşe Yılmaz", LegalEntityType.SoleProprietorship, "Kadıköy", "12345678951", null));

        exception.Code.ShouldBe(SharedErrorCodes.TenantProfileInvalidTaxNumber);
    }

    /// <summary>Şahıs şirketinde vergi kimliği TCKN'dir - VKN kabul edilmemeli.</summary>
    [Fact]
    public void SetCompany_Should_Reject_A_Vkn_For_A_Sole_Proprietorship()
    {
        var profile = CreateProfile();

        var exception = Assert.Throws<BusinessException>(() =>
            profile.SetCompany("Ayşe Yılmaz", LegalEntityType.SoleProprietorship, "Kadıköy", "4840847211", null));

        exception.Code.ShouldBe(SharedErrorCodes.TenantProfileInvalidTaxNumber);
    }

    [Fact]
    public void SetCompany_Should_Require_The_Legal_Entity_Type_When_A_Tax_Number_Is_Given()
    {
        var profile = CreateProfile();

        var exception = Assert.Throws<BusinessException>(() =>
            profile.SetCompany("Yıldız Restoran", null, "Kadıköy", "4840847211", null));

        exception.Code.ShouldBe(SharedErrorCodes.TenantProfileLegalEntityTypeRequired);
    }

    [Fact]
    public void SetCompany_Should_Allow_An_Empty_Tax_Number()
    {
        var profile = CreateProfile();

        profile.SetCompany("Yıldız Restoran", LegalEntityType.LimitedCompany, "Kadıköy", null, null);

        profile.TaxNumber.ShouldBeNull();
    }

    /* ---------------- Fatura adresi ---------------- */

    [Fact]
    public void EffectiveBillingAddress_Should_Fall_Back_To_The_Business_Address()
    {
        var profile = CreateProfile();
        var businessAddress = CompleteAddress();

        profile.SetBusinessAddress(businessAddress);
        profile.SetBilling("fatura@example.com", null, isEInvoiceTaxpayer: false);

        profile.EffectiveBillingAddress.ShouldBe(businessAddress);
    }

    [Fact]
    public void EffectiveBillingAddress_Should_Prefer_An_Explicit_Billing_Address()
    {
        var profile = CreateProfile();
        var billingAddress = new Address("Türkiye", "Ankara", "Çankaya", "Atatürk Bul. No:5", "06680");

        profile.SetBusinessAddress(CompleteAddress());
        profile.SetBilling("fatura@example.com", billingAddress, isEInvoiceTaxpayer: true);

        profile.EffectiveBillingAddress.ShouldBe(billingAddress);
    }

    /* ---------------- Tamamlanma yüzdesi ---------------- */

    [Fact]
    public void CompletionPercentage_Should_Be_Zero_For_A_Brand_New_Profile()
    {
        CreateProfile().CompletionPercentage.ShouldBe(0);
    }

    [Fact]
    public void CompletionPercentage_Should_Count_Only_Fully_Completed_Sections()
    {
        var profile = CreateProfile();

        // Yetkili kişi bölümü yarım: telefon yok.
        profile.SetContact("Ayşe Yılmaz", "İşletme Müdürü", "ayse@example.com", null);
        profile.CompletionPercentage.ShouldBe(0);

        // Tamamlanınca bölüm sayılır.
        profile.SetContact("Ayşe Yılmaz", "İşletme Müdürü", "ayse@example.com", "05321112233");
        profile.CompletionPercentage.ShouldBe(20);
    }

    [Fact]
    public void CompletionPercentage_Should_Reach_One_Hundred_When_Every_Section_Is_Filled()
    {
        var profile = CreateProfile();

        profile.SetContact("Ayşe Yılmaz", "İşletme Müdürü", "ayse@example.com", "05321112233");
        profile.SetCompany("Yıldız Restoran A.Ş.", LegalEntityType.JointStockCompany, "Kadıköy", "4840847211", null);
        profile.SetBusinessAddress(CompleteAddress());
        profile.SetBusiness(BusinessType.Restaurant, TenantServiceTypes.DineIn | TenantServiceTypes.Takeaway, 80, 1, EmployeeRange.SixToTen);
        profile.SetBilling("fatura@example.com", null, isEInvoiceTaxpayer: true);

        profile.CompletionPercentage.ShouldBe(100);
    }

    /* ---------------- Diğer ---------------- */

    [Fact]
    public void SetBusiness_Should_Reject_A_Negative_Seat_Capacity()
    {
        var profile = CreateProfile();

        var exception = Assert.Throws<BusinessException>(() =>
            profile.SetBusiness(BusinessType.Cafe, TenantServiceTypes.DineIn, -1, null, null));

        exception.Code.ShouldBe(SharedErrorCodes.TenantProfileInvalidSeatCapacity);
    }

    [Theory]
    [InlineData("@yildizrestoran", "yildizrestoran")]
    [InlineData("yildizrestoran", "yildizrestoran")]
    [InlineData("  @yildizrestoran  ", "yildizrestoran")]
    public void SetChannels_Should_Store_The_Instagram_Handle_Without_The_At_Sign(string input, string expected)
    {
        var profile = CreateProfile();

        profile.SetChannels("https://yildizrestoran.com", input);

        profile.InstagramHandle.ShouldBe(expected);
    }

    [Fact]
    public void MarkContactEmailVerified_Should_Require_A_Contact_Email()
    {
        var profile = CreateProfile();

        var exception = Assert.Throws<BusinessException>(() =>
            profile.MarkContactEmailVerified(DateTime.Now));

        exception.Code.ShouldBe(SharedErrorCodes.TenantProfileContactEmailMissing);
    }
}
