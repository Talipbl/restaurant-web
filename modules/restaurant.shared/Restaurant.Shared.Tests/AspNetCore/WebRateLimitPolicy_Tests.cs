using System;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Http;
using Restaurant.Shared.RateLimiting;
using Shouldly;
using Xunit;

namespace Restaurant.Shared.Tests.AspNetCore;

/// <summary>
/// bkz. REST-332 (specs/active/0001-davet-linki-kotasi.md) - bulut host'unun istek kotası kararı.
///
/// Kota kararı host'un içinde bir lambda iken test edilemiyordu; hangi adresin hangi kotaya
/// düştüğü burada sabitlenir. "Sınırlayıcı" testleri kararı gerçek <see cref="PartitionedRateLimiter"/>
/// ile sarıp izin ister - HTTP sunucusu olmadan, üretimdeki sınırlayıcının kendisiyle.
/// </summary>
public class WebRateLimitPolicy_Tests
{
    private const string IpA = "203.0.113.10";
    private const string IpB = "203.0.113.20";

    private static PartitionedRateLimiter<(string Method, string Path, string? Ip)> CreateLimiter()
    {
        return PartitionedRateLimiter.Create<(string Method, string Path, string? Ip), string>(request =>
            WebRateLimitPolicy.GetPartition(request.Method, request.Path, request.Ip));
    }

    private static bool TryAcquire(
        PartitionedRateLimiter<(string Method, string Path, string? Ip)> limiter, string path, string? ip, string method = "GET")
    {
        using var lease = limiter.AttemptAcquire((method, path, ip));
        return lease.IsAcquired;
    }

    private static int CountAcquired(
        PartitionedRateLimiter<(string Method, string Path, string? Ip)> limiter, string path, string? ip, int attempts)
    {
        var acquired = 0;
        for (var i = 0; i < attempts; i++)
        {
            if (TryAcquire(limiter, path, ip))
            {
                acquired++;
            }
        }

        return acquired;
    }

    #region Sınıflandırma

    [Theory]
    [InlineData("/app/onboarding")]
    [InlineData("/app/onboarding/abc123")]
    [InlineData("/APP/ONBOARDING")]
    public void Wizard_Page_Should_Fall_Into_The_Wizard_Quota(string path)
    {
        WebRateLimitPolicy.Classify("GET", path).ShouldBe(WebRateLimitScope.OnboardingWizard);
    }

    [Theory]
    [InlineData("/api/order/orders")]
    [InlineData("/api/product/products")]
    [InlineData("/api/inventory/ingredients")]
    [InlineData("/api/recipe/recipes")]
    [InlineData("/api/shared/business-days")]
    [InlineData("/API/Order/orders")]
    public void Application_Api_Should_Fall_Into_The_Api_Quota(string path)
    {
        WebRateLimitPolicy.Classify("GET", path).ShouldBe(WebRateLimitScope.ApplicationApi);
        WebRateLimitPolicy.Classify("POST", path).ShouldBe(WebRateLimitScope.ApplicationApi);
    }

    [Theory]
    [InlineData("/api/abp/application-configuration")]
    [InlineData("/connect/token")]
    [InlineData("/swagger/index.html")]
    [InlineData("/health")]
    [InlineData("/")]
    [InlineData("/app")]
    [InlineData("/app/onboardingx")]
    [InlineData("/api/orderx")]
    public void Infrastructure_And_Pages_Should_Not_Be_Limited(string path)
    {
        WebRateLimitPolicy.Classify("GET", path).ShouldBe(WebRateLimitScope.Unlimited);
    }

    [Theory]
    [InlineData("/api/order/orders")]
    [InlineData("/app/onboarding")]
    public void Cors_Preflight_Should_Never_Be_Limited(string path)
    {
        WebRateLimitPolicy.Classify("OPTIONS", path).ShouldBe(WebRateLimitScope.Unlimited);
        WebRateLimitPolicy.Classify("options", path).ShouldBe(WebRateLimitScope.Unlimited);
    }

    /// <summary>
    /// KARAKTERİZASYON (plan 0001 adım 1): davet linki adresi bugün hiçbir kotaya girmiyor. Bu,
    /// REST-332'nin düzelttiği hatadır; adım 2'de bu test bilerek tersine çevrilir.
    /// </summary>
    [Theory]
    [InlineData("/onboarding")]
    [InlineData("/onboarding/abc123")]
    public void Characterization_Invite_Link_Is_Not_Limited_Today(string path)
    {
        WebRateLimitPolicy.Classify("GET", path).ShouldBe(WebRateLimitScope.Unlimited);
    }

    #endregion

    #region Kota değerleri

    [Fact]
    public void Wizard_Quota_Should_Be_Ten_Per_Minute_Without_Queueing()
    {
        var options = WebRateLimitPolicy.CreateOptions(WebRateLimitScope.OnboardingWizard);

        options.ShouldNotBeNull();
        options.PermitLimit.ShouldBe(10);
        options.Window.ShouldBe(TimeSpan.FromMinutes(1));
        options.QueueLimit.ShouldBe(0);
        options.AutoReplenishment.ShouldBeTrue();
    }

    [Fact]
    public void Api_Quota_Should_Be_One_Hundred_Twenty_Per_Minute_Without_Queueing()
    {
        var options = WebRateLimitPolicy.CreateOptions(WebRateLimitScope.ApplicationApi);

        options.ShouldNotBeNull();
        options.PermitLimit.ShouldBe(120);
        options.Window.ShouldBe(TimeSpan.FromMinutes(1));
        options.QueueLimit.ShouldBe(0);
        options.AutoReplenishment.ShouldBeTrue();
    }

    [Fact]
    public void Unlimited_Scope_Should_Have_No_Quota()
    {
        WebRateLimitPolicy.CreateOptions(WebRateLimitScope.Unlimited).ShouldBeNull();
    }

    #endregion

    #region Sınırlayıcı

    [Fact]
    public void Wizard_Should_Allow_Ten_Requests_Per_Ip_Then_Reject()
    {
        using var limiter = CreateLimiter();

        CountAcquired(limiter, "/app/onboarding", IpA, attempts: 10).ShouldBe(10);
        TryAcquire(limiter, "/app/onboarding", IpA).ShouldBeFalse();

        // Kota IP başınadır.
        TryAcquire(limiter, "/app/onboarding", IpB).ShouldBeTrue();
    }

    [Fact]
    public void Api_Should_Allow_One_Hundred_Twenty_Requests_Per_Ip_Then_Reject()
    {
        using var limiter = CreateLimiter();

        // Kota modül başına değil IP başınadır: farklı modüllerin istekleri aynı sayacı tüketir.
        CountAcquired(limiter, "/api/order/orders", IpA, attempts: 60).ShouldBe(60);
        CountAcquired(limiter, "/api/product/products", IpA, attempts: 60).ShouldBe(60);
        TryAcquire(limiter, "/api/shared/business-days", IpA).ShouldBeFalse();

        TryAcquire(limiter, "/api/order/orders", IpB).ShouldBeTrue();
    }

    [Fact]
    public void Wizard_And_Api_Should_Not_Consume_Each_Others_Quota()
    {
        using var limiter = CreateLimiter();

        CountAcquired(limiter, "/app/onboarding", IpA, attempts: 10).ShouldBe(10);
        TryAcquire(limiter, "/app/onboarding", IpA).ShouldBeFalse();

        TryAcquire(limiter, "/api/order/orders", IpA).ShouldBeTrue();
    }

    [Fact]
    public void Infrastructure_And_Preflight_Should_Never_Be_Rejected()
    {
        using var limiter = CreateLimiter();

        CountAcquired(limiter, "/api/abp/application-configuration", IpA, attempts: 500).ShouldBe(500);

        for (var i = 0; i < 500; i++)
        {
            TryAcquire(limiter, "/api/order/orders", IpA, method: "OPTIONS").ShouldBeTrue();
        }
    }

    [Fact]
    public void Requests_Without_A_Remote_Ip_Should_Share_One_Counter()
    {
        using var limiter = CreateLimiter();

        CountAcquired(limiter, "/app/onboarding", ip: null, attempts: 10).ShouldBe(10);
        TryAcquire(limiter, "/app/onboarding", ip: null).ShouldBeFalse();
        TryAcquire(limiter, "/app/onboarding", ip: "").ShouldBeFalse();
    }

    #endregion
}
