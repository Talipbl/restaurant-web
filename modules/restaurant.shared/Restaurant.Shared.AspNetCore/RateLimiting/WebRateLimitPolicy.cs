using System;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Http;
using Restaurant.Shared.Onboarding;

namespace Restaurant.Shared.RateLimiting;

/// <summary>Bir isteğin hangi kota bölmesine düştüğü.</summary>
public enum WebRateLimitScope
{
    /// <summary>Kotasız: CORS ön istekleri ve altyapı uçları (kimlik, yapılandırma, sağlık, Swagger).</summary>
    Unlimited = 0,

    /// <summary>Onboarding wizard sayfası (<see cref="OnboardingEnforcementPolicy.OnboardingPath"/>).</summary>
    OnboardingWizard = 1,

    /// <summary>İş modüllerinin uygulama servisi uçları.</summary>
    ApplicationApi = 2,

    /// <summary>Davet linkinin tüketildiği adres (<see cref="OnboardingInviteLinkBuilder.PathPrefix"/>).</summary>
    OnboardingInvite = 3,

    /// <summary>
    /// Şube kutusunun olay ucu (<see cref="WebRateLimitPolicy.BranchBoxEventsPath"/>). Sayacı uygulama
    /// API'sinden ayrıdır: kesinti sonrası biriken olaylar aynı IP'deki personelin kotasını tüketmez.
    /// </summary>
    BranchBoxEvents = 4
}

/// <summary>
/// Bulut host'unun istek kotası kararı: istek (yöntem, yol, IP) → kota bölmesi.
///
/// Karar host'un içinde bir lambda iken test edilemiyordu ve kotanın hedeflediği adres ile uç
/// noktasının adresi ayrı sabitlerden geldiği için birbirinden sessizce kopabiliyordu. Bu yüzden
/// saf bir fonksiyona ayrıldı ve <c>WebRateLimitPolicy_Tests</c>'te sabitlendi.
/// </summary>
public static class WebRateLimitPolicy
{
    public const int OnboardingPermitLimit = 10;
    public const int ApplicationApiPermitLimit = 120;
    public const int BranchBoxEventsPermitLimit = 120;

    /// <summary>Senkron modülündeki <c>SyncEventController</c> rotası; o değişirse bu sabit de değişmeli.</summary>
    public const string BranchBoxEventsPath = "/api/sync/events";

    public static readonly TimeSpan Window = TimeSpan.FromMinutes(1);

    private const string UnlimitedPartitionKey = "infrastructure";
    private const string UnknownRemoteIp = "unknown";

    public static WebRateLimitScope Classify(string? method, PathString path)
    {
        // CORS preflight istekleri işlevsel API trafiği değildir. Bunları sınırlamak, tarayıcıda
        // gerçek 429 yanıtının CORS hatası olarak görünmesine neden olur.
        if (method != null && HttpMethods.IsOptions(method))
        {
            return WebRateLimitScope.Unlimited;
        }

        if (path.StartsWithSegments(OnboardingEnforcementPolicy.OnboardingPath))
        {
            return WebRateLimitScope.OnboardingWizard;
        }

        // Davet kotası, linkin gerçekten tüketildiği adrese uygulanır. Önek, linki
        // ÜRETEN sabitle aynıdır. Sayfanın kendi rotası (OnboardingInvite.cshtml, @page) hâlâ ayrı bir
        // yazıdır; o değişirse bu sabit de değişmeli.
        if (path.StartsWithSegments(OnboardingInviteLinkBuilder.PathPrefix))
        {
            return WebRateLimitScope.OnboardingInvite;
        }

        if (path.StartsWithSegments(BranchBoxEventsPath))
        {
            return WebRateLimitScope.BranchBoxEvents;
        }

        return IsExposedApplicationServiceRequest(path)
            ? WebRateLimitScope.ApplicationApi
            : WebRateLimitScope.Unlimited;
    }

    /// <summary>Sayaç anahtarı. Aynı anahtar aynı sayacı paylaşır; kapsamlar birbirinin kotasını tüketmez.</summary>
    public static string GetPartitionKey(WebRateLimitScope scope, string? remoteIp)
    {
        var ip = string.IsNullOrEmpty(remoteIp) ? UnknownRemoteIp : remoteIp;

        return scope switch
        {
            WebRateLimitScope.OnboardingWizard => "onboarding-wizard:" + ip,
            WebRateLimitScope.OnboardingInvite => "onboarding-invite:" + ip,
            WebRateLimitScope.ApplicationApi => ip,
            WebRateLimitScope.BranchBoxEvents => "branch-box-events:" + ip,
            _ => UnlimitedPartitionKey
        };
    }

    /// <summary>Kapsamın sabit pencereli kotası; kotasız kapsam için <c>null</c>.</summary>
    public static FixedWindowRateLimiterOptions? CreateOptions(WebRateLimitScope scope)
    {
        int permitLimit;
        switch (scope)
        {
            case WebRateLimitScope.OnboardingWizard:
            case WebRateLimitScope.OnboardingInvite:
                permitLimit = OnboardingPermitLimit;
                break;
            case WebRateLimitScope.ApplicationApi:
                permitLimit = ApplicationApiPermitLimit;
                break;
            case WebRateLimitScope.BranchBoxEvents:
                permitLimit = BranchBoxEventsPermitLimit;
                break;
            default:
                return null;
        }

        return new FixedWindowRateLimiterOptions
        {
            PermitLimit = permitLimit,
            Window = Window,
            QueueLimit = 0,
            AutoReplenishment = true
        };
    }

    public static RateLimitPartition<string> GetPartition(string? method, PathString path, string? remoteIp)
    {
        var scope = Classify(method, path);
        var partitionKey = GetPartitionKey(scope, remoteIp);

        return CreateOptions(scope) == null
            ? RateLimitPartition.GetNoLimiter(partitionKey)
            : RateLimitPartition.GetFixedWindowLimiter(partitionKey, _ => CreateOptions(scope)!);
    }

    // ABP/OpenIddict altyapı endpoint'leri (ör. /api/abp, /connect, Swagger ve health)
    // uygulama servislerinin API kotasını tüketmez. Yeni bir iş modülü eklendiğinde bu
    // listeye route öneki de eklenmelidir.
    // DİKKAT: liste eksiktir ve "/api/product", "/api/recipe" önekleri gerçek rotalarla
    // ("api/products", "api/recipes") eşleşmez; güncel durum docs/security.md "Input & output".
    private static bool IsExposedApplicationServiceRequest(PathString path) =>
        path.StartsWithSegments("/api/order")
        || path.StartsWithSegments("/api/product")
        || path.StartsWithSegments("/api/inventory")
        || path.StartsWithSegments("/api/recipe")
        || path.StartsWithSegments("/api/shared");
}
