using System;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Http;
using Restaurant.Shared.RateLimiting;
using Shouldly;
using Xunit;

namespace Restaurant.Shared.Tests.AspNetCore;

/// <summary>
/// Bulut host'unun istek kotası kararı.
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

    /// <summary>
    /// KARAKTERİZASYON: bu test önek LİSTESİNİ sabitler, gerçek rotaları değil. Listedeki
    /// "/api/product" ve "/api/recipe" önekleri segment sınırı yüzünden gerçek rotalarla
    /// ("api/products", "api/recipes") eşleşmez; onlar ve başka uçlar kotasızdır (tam liste:
    /// docs/security.md "Input and output"). Bu bilinen ayrı bir açıktır; burada bilerek "doğru
    /// davranış" diye sabitlenmedi.
    /// </summary>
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
    /// Davet adresi ve altındaki her yol davet kotasına girer; eşleşme büyük/küçük harfe duyarsızdır.
    /// </summary>
    [Theory]
    [InlineData("/onboarding")]
    [InlineData("/onboarding/abc123")]
    [InlineData("/onboarding/abc123/extra")]
    [InlineData("/ONBOARDING/abc123")]
    [InlineData("/Onboarding")]
    public void Invite_Link_Should_Fall_Into_The_Invite_Quota(string path)
    {
        WebRateLimitPolicy.Classify("GET", path).ShouldBe(WebRateLimitScope.OnboardingInvite);
        WebRateLimitPolicy.Classify("POST", path).ShouldBe(WebRateLimitScope.OnboardingInvite);
    }

    /// <summary>Şube kutusunun anonim olay ucu kendi kotasına girer; komut ucu bu işin kapsamı değildir.</summary>
    [Theory]
    [InlineData("/api/sync/events", WebRateLimitScope.BranchBoxEvents)]
    [InlineData("/API/Sync/Events", WebRateLimitScope.BranchBoxEvents)]
    [InlineData("/api/sync/eventsx", WebRateLimitScope.Unlimited)]
    public void Branch_Box_Events_Should_Fall_Into_Their_Own_Quota(string path, WebRateLimitScope expected)
    {
        WebRateLimitPolicy.Classify("POST", path).ShouldBe(expected);
    }

    /// <summary>Eşleşme segment sınırına saygı duyar; benzer adlı yollar davet kotasına girmez.</summary>
    [Theory]
    [InlineData("/onboardingx", WebRateLimitScope.Unlimited)]
    [InlineData("/onboarding-status", WebRateLimitScope.Unlimited)]
    [InlineData("/app/onboarding", WebRateLimitScope.OnboardingWizard)]
    [InlineData("/api/onboarding/state", WebRateLimitScope.Unlimited)]
    public void Invite_Quota_Should_Respect_Segment_Boundaries(string path, WebRateLimitScope expected)
    {
        WebRateLimitPolicy.Classify("GET", path).ShouldBe(expected);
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
    public void Branch_Box_Events_Quota_Should_Be_One_Hundred_Twenty_Per_Minute_Without_Queueing()
    {
        var options = WebRateLimitPolicy.CreateOptions(WebRateLimitScope.BranchBoxEvents);

        options.ShouldNotBeNull();
        options.PermitLimit.ShouldBe(120);
        options.Window.ShouldBe(TimeSpan.FromMinutes(1));
        options.QueueLimit.ShouldBe(0);
        options.AutoReplenishment.ShouldBeTrue();
    }

    /// <summary>Davet kotası dakikada 10 istektir; pencere 1 dakikada yenilenir.</summary>
    [Fact]
    public void Invite_Quota_Should_Be_Ten_Per_Minute_Without_Queueing()
    {
        var options = WebRateLimitPolicy.CreateOptions(WebRateLimitScope.OnboardingInvite);

        options.ShouldNotBeNull();
        options.PermitLimit.ShouldBe(10);
        options.Window.ShouldBe(TimeSpan.FromMinutes(1));
        options.QueueLimit.ShouldBe(0);
        options.AutoReplenishment.ShouldBeTrue();
    }

    /// <summary>Her kapsamın sayaç anahtarı ayrıdır ve IP'yi taşır.</summary>
    [Fact]
    public void Each_Scope_Should_Have_Its_Own_Counter_Per_Ip()
    {
        var invite = WebRateLimitPolicy.GetPartitionKey(WebRateLimitScope.OnboardingInvite, IpA);
        var wizard = WebRateLimitPolicy.GetPartitionKey(WebRateLimitScope.OnboardingWizard, IpA);
        var api = WebRateLimitPolicy.GetPartitionKey(WebRateLimitScope.ApplicationApi, IpA);
        var events = WebRateLimitPolicy.GetPartitionKey(WebRateLimitScope.BranchBoxEvents, IpA);

        new[] { invite, wizard, api, events }.ShouldBeUnique();
        invite.ShouldContain(IpA);
        WebRateLimitPolicy.GetPartitionKey(WebRateLimitScope.OnboardingInvite, IpB).ShouldNotBe(invite);
    }

    [Fact]
    public void Unlimited_Scope_Should_Have_No_Quota()
    {
        WebRateLimitPolicy.CreateOptions(WebRateLimitScope.Unlimited).ShouldBeNull();
    }

    #endregion

    #region Sınırlayıcı

    /// <summary>Aynı IP'den bir pencerede ilk 10 davet isteği işlenir, 11. ve sonrası reddedilir.</summary>
    [Fact]
    public void Invite_Link_Should_Allow_Ten_Requests_Per_Ip_Then_Reject()
    {
        using var limiter = CreateLimiter();

        // Token geçerli olsun olmasın: kota adrese bakar, farklı tokenlar aynı sayacı tüketir.
        for (var i = 0; i < 10; i++)
        {
            TryAcquire(limiter, "/onboarding/token-" + i, IpA).ShouldBeTrue();
        }

        TryAcquire(limiter, "/onboarding/token-10", IpA).ShouldBeFalse();
        TryAcquire(limiter, "/onboarding/token-11", IpA).ShouldBeFalse();
    }

    /// <summary>Bir adresin kotasını doldurması başka adresi etkilemez.</summary>
    [Fact]
    public void Invite_Quota_Should_Be_Per_Ip()
    {
        using var limiter = CreateLimiter();

        CountAcquired(limiter, "/onboarding/abc123", IpA, attempts: 10).ShouldBe(10);
        TryAcquire(limiter, "/onboarding/abc123", IpA).ShouldBeFalse();

        CountAcquired(limiter, "/onboarding/abc123", IpB, attempts: 10).ShouldBe(10);
    }

    /// <summary>Davet, wizard ve API kotaları birbirinin sayacını tüketmez.</summary>
    [Fact]
    public void Invite_Wizard_And_Api_Should_Not_Consume_Each_Others_Quota()
    {
        using var limiter = CreateLimiter();

        // Wizard ve API istekleri davet kotasını tüketmez.
        CountAcquired(limiter, "/app/onboarding", IpA, attempts: 10).ShouldBe(10);
        CountAcquired(limiter, "/api/order/orders", IpA, attempts: 120).ShouldBe(120);
        CountAcquired(limiter, "/onboarding/abc123", IpA, attempts: 10).ShouldBe(10);

        // Üçü de kendi sınırında durur.
        TryAcquire(limiter, "/onboarding/abc123", IpA).ShouldBeFalse();
        TryAcquire(limiter, "/app/onboarding", IpA).ShouldBeFalse();
        TryAcquire(limiter, "/api/order/orders", IpA).ShouldBeFalse();
    }

    /// <summary>Davet kotası dolmuşken wizard ve API hâlâ izin alır (davet onların kotasını tüketmez).</summary>
    [Fact]
    public void Exhausted_Invite_Quota_Should_Not_Block_Wizard_Or_Api()
    {
        using var limiter = CreateLimiter();

        CountAcquired(limiter, "/onboarding/abc123", IpA, attempts: 11).ShouldBe(10);

        CountAcquired(limiter, "/app/onboarding", IpA, attempts: 10).ShouldBe(10);
        CountAcquired(limiter, "/api/order/orders", IpA, attempts: 120).ShouldBe(120);
    }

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
