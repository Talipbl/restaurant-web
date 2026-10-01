using Restaurant.Shared.MultiTenancy;
using Shouldly;
using Xunit;

namespace Restaurant.Shared.Tests.DomainServices;

/// <summary>bkz. REST-239 - özel alan adı normalizasyonu (şema/port/yol ayıklama, IDN → punycode).</summary>
public class TenantHostnameNormalizer_Tests
{
    [Theory]
    [InlineData("siparis.yildizrestoran.com", "siparis.yildizrestoran.com")]
    [InlineData("https://siparis.YildizRestoran.com/menu", "siparis.yildizrestoran.com")]
    [InlineData("http://siparis.yildizrestoran.com:8080/", "siparis.yildizrestoran.com")]
    [InlineData("siparis.yildizrestoran.com:443", "siparis.yildizrestoran.com")]
    [InlineData("siparis.yildizrestoran.com.", "siparis.yildizrestoran.com")]
    [InlineData("  siparis.yildizrestoran.com  ", "siparis.yildizrestoran.com")]
    public void Normalize_Strips_Scheme_Port_Path_And_Trailing_Dot(string input, string expected)
    {
        TenantHostnameNormalizer.Normalize(input).ShouldBe(expected);
    }

    [Fact]
    public void Normalize_Converts_Turkish_Domain_To_Punycode()
    {
        var result = TenantHostnameNormalizer.Normalize("şirket.com");

        result.ShouldBe("xn--irket-idb.com");
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData(null)]
    public void Normalize_Empty_Input_Returns_Empty_String(string? input)
    {
        TenantHostnameNormalizer.Normalize(input).ShouldBe(string.Empty);
    }

    [Theory]
    [InlineData("restaurant-web.com", "restaurant-web.com", true)]
    [InlineData("RESTAURANT-WEB.COM", "restaurant-web.com", true)]
    [InlineData("yildiz-restoran.restaurant-web.com", "restaurant-web.com", true)]
    [InlineData("siparis.yildizrestoran.com", "restaurant-web.com", false)]
    [InlineData("notrestaurant-web.com", "restaurant-web.com", false)]
    public void IsUnderRootDomain_Detects_Root_Domain_And_Subdomains(string hostname, string rootDomain, bool expected)
    {
        TenantHostnameNormalizer.IsUnderRootDomain(hostname, rootDomain).ShouldBe(expected);
    }
}
