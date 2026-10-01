using Restaurant.Shared.Onboarding;
using Shouldly;
using Xunit;

namespace Restaurant.Shared.Tests.DomainServices;

/// <summary>
/// bkz. REST-269 - hangi yolların zorlamadan muaf olduğu kararı.
///
/// Bu listeden bir yolun düşmesi kullanıcıyı wizard'ı BİTİREMEZ halde kilitler (FED-160'ta canlı
/// olarak yaşanan tuzak), fazladan bir yolun eklenmesi ise kurulumu tamamlamamış bir oturuma
/// uygulamanın geri kalanını açar. İki hata da sessizdir; bu yüzden karar saf bir fonksiyona
/// ayrıldı ve buradan test ediliyor.
/// </summary>
public class OnboardingEnforcementPolicy_Tests
{
    [Theory]
    [InlineData("/app/onboarding")]
    [InlineData("/app/onboarding/abc123")]
    [InlineData("/api/onboarding")]
    [InlineData("/api/onboarding/state")]
    [InlineData("/api/abp/application-configuration")]
    [InlineData("/account/logout")]
    [InlineData("/api/shared/user-pin")]
    [InlineData("/api/shared/user-pin/status")]
    public void Wizard_Should_Be_Reachable(string path)
    {
        OnboardingEnforcementPolicy.IsExempt(path).ShouldBeTrue();
    }

    [Theory]
    [InlineData("/api/product/products")]
    [InlineData("/api/order/orders")]
    [InlineData("/api/shared/organization-units")]
    [InlineData("/Orders")]
    [InlineData("/")]
    // Wizard React uygulamasının içindedir (/app/onboarding). Kökteki /onboarding/{token} davet
    // sayfasıdır: anonim açılır, zorlama yalnız kimliği doğrulanmış kullanıcıya uygulandığı için
    // muafiyet listesinde yer almaz.
    [InlineData("/onboarding")]
    public void Everything_Else_Should_Be_Blocked(string path)
    {
        OnboardingEnforcementPolicy.IsExempt(path).ShouldBeFalse();
    }

    /// <summary>
    /// Önek eşleşmesi segment sınırına saygı duymalı: "/api/onboardingx" muafiyet listesindeki
    /// "/api/onboarding" ile eşleşirse, adı öyle başlayan herhangi bir uç zorlamayı atlatırdı.
    /// </summary>
    [Theory]
    [InlineData("/onboardingx")]
    [InlineData("/app/onboardingx")]
    [InlineData("/api/onboardingx")]
    [InlineData("/api/shared/user-pinned")]
    public void Prefix_Matching_Should_Respect_Segment_Boundaries(string path)
    {
        OnboardingEnforcementPolicy.IsExempt(path).ShouldBeFalse();
    }

    [Theory]
    [InlineData("/APP/ONBOARDING")]
    [InlineData("/Api/Onboarding/state")]
    public void Matching_Should_Be_Case_Insensitive(string path)
    {
        OnboardingEnforcementPolicy.IsExempt(path).ShouldBeTrue();
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public void Empty_Paths_Should_Not_Be_Exempt(string? path)
    {
        OnboardingEnforcementPolicy.IsExempt(path).ShouldBeFalse();
    }

    [Theory]
    [InlineData("/api/product/products", true)]
    [InlineData("/api", true)]
    [InlineData("/Orders", false)]
    [InlineData("/", false)]
    [InlineData("/apixyz", false)]
    public void Api_Requests_Should_Be_Told_Apart_From_Page_Requests(string path, bool expected)
    {
        OnboardingEnforcementPolicy.IsApiRequest(path).ShouldBe(expected);
    }
}
