using System;
using Restaurant.Shared.MultiTenancy;
using Shouldly;
using Xunit;

namespace Restaurant.Shared.Tests.DomainServices;

/// <summary>bkz. REST-236 - Türkçe görünen addan DNS-safe subdomain slug'ı üretimi.</summary>
public class TenantSlugGenerator_Tests
{
    [Theory]
    [InlineData("Yıldız Restoran", "yildiz-restoran")]
    [InlineData("Şişli Şube", "sisli-sube")]
    [InlineData("Öğrenci Lokantası", "ogrenci-lokantasi")]
    [InlineData("Çınar Cafe", "cinar-cafe")]
    [InlineData("Ümit'in Yeri", "umit-in-yeri")]
    public void Slugify_Transliterates_Turkish_Characters(string displayName, string expectedSlug)
    {
        TenantSlugGenerator.Slugify(displayName).ShouldBe(expectedSlug);
    }

    [Theory]
    [InlineData("Yıldız    Restoran", "yildiz-restoran")]
    [InlineData("  Baştan Sona  ", "bastan-sona")]
    [InlineData("--Çift--Tire--", "cift-tire")]
    public void Slugify_Collapses_Whitespace_And_Trims_Leading_Trailing_Dashes(string displayName, string expectedSlug)
    {
        TenantSlugGenerator.Slugify(displayName).ShouldBe(expectedSlug);
    }

    [Fact]
    public void Slugify_Truncates_To_MaxLength_And_Trims_Trailing_Dash()
    {
        var displayName = new string('a', TenantSlugGenerator.MaxLength) + "-fazlalik";

        var slug = TenantSlugGenerator.Slugify(displayName);

        slug.Length.ShouldBeLessThanOrEqualTo(TenantSlugGenerator.MaxLength);
        slug.ShouldNotEndWith("-");
    }

    [Fact]
    public void Slugify_Empty_Input_Returns_Empty_String()
    {
        TenantSlugGenerator.Slugify("   ").ShouldBe(string.Empty);
    }

    [Theory]
    [InlineData("yildiz-restoran", true)]
    [InlineData("abc", true)]
    [InlineData("a1-b2-c3", true)]
    [InlineData("ab", false)] // MinLength altında
    [InlineData("-yildiz", false)] // baştaki tire
    [InlineData("yildiz-", false)] // sondaki tire
    [InlineData("yildiz--restoran", false)] // ardışık tire
    [InlineData("Yildiz-Restoran", false)] // büyük harf
    [InlineData("yildiz_restoran", false)] // alt tire
    [InlineData("yıldız-restoran", false)] // Türkçe karakter
    [InlineData("", false)]
    [InlineData(null, false)]
    public void IsValidFormat_Validates_Slug_Shape(string slug, bool expected)
    {
        TenantSlugGenerator.IsValidFormat(slug).ShouldBe(expected);
    }

    [Fact]
    public void IsValidFormat_Rejects_Slug_Longer_Than_MaxLength()
    {
        var tooLong = new string('a', TenantSlugGenerator.MaxLength + 1);

        TenantSlugGenerator.IsValidFormat(tooLong).ShouldBeFalse();
    }

    [Theory]
    [InlineData("www")]
    [InlineData("admin")]
    [InlineData("API")] // büyük/küçük harf duyarsız
    public void IsReserved_Detects_Default_Reserved_Slugs(string slug)
    {
        TenantSlugGenerator.IsReserved(slug).ShouldBeTrue();
    }

    [Fact]
    public void IsReserved_Checks_Additional_Reserved_Slugs()
    {
        TenantSlugGenerator.IsReserved("ozel-yasakli", new[] { "ozel-yasakli" }).ShouldBeTrue();
        TenantSlugGenerator.IsReserved("yildiz-restoran", new[] { "ozel-yasakli" }).ShouldBeFalse();
    }

    [Fact]
    public void IsReserved_Returns_False_For_Normal_Slug()
    {
        TenantSlugGenerator.IsReserved("yildiz-restoran").ShouldBeFalse();
    }

    [Theory]
    [InlineData("yildiz-restoran", 2, "yildiz-restoran-2")]
    [InlineData("yildiz-restoran", 3, "yildiz-restoran-3")]
    public void AppendCollisionSuffix_Numbers_The_Slug(string slug, int attempt, string expected)
    {
        TenantSlugGenerator.AppendCollisionSuffix(slug, attempt).ShouldBe(expected);
    }

    [Fact]
    public void AppendCollisionSuffix_Throws_For_Attempt_Below_Two()
    {
        Should.Throw<ArgumentOutOfRangeException>(() => TenantSlugGenerator.AppendCollisionSuffix("yildiz-restoran", 1));
    }

    [Fact]
    public void AppendCollisionSuffix_Keeps_Result_Within_MaxLength()
    {
        var longSlug = new string('a', TenantSlugGenerator.MaxLength);

        var result = TenantSlugGenerator.AppendCollisionSuffix(longSlug, 2);

        result.Length.ShouldBeLessThanOrEqualTo(TenantSlugGenerator.MaxLength);
        result.ShouldEndWith("-2");
    }
}
