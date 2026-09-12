using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Options;
using Restaurant.Sync.Runtime;

namespace Restaurant.BranchBox.Security;

/// <summary>
/// Kullanıcı listesi tazeliğini kontrol eden sağlık denetimi. Bu denetim, BranchBox'ın çevrimdışı oturum açma yeteneğini etkileyen kullanıcı listesi senkronizasyon durumunu değerlendirir.
/// </summary>
public sealed class BranchBoxIdentityFreshnessHealthCheck : IHealthCheck
{
    private readonly IIdentityFreshnessProvider _provider;
    private readonly BranchBoxOptions _options;

    public BranchBoxIdentityFreshnessHealthCheck(
        IIdentityFreshnessProvider provider,
        IOptions<BranchBoxOptions> options)
    {
        _provider = provider;
        _options = options.Value;
    }

    public async Task<HealthCheckResult> CheckHealthAsync(
        HealthCheckContext context,
        CancellationToken cancellationToken = default)
    {
        var freshness = await _provider.GetAsync();

        var data = new Dictionary<string, object>
        {
            ["hasEverSynced"] = freshness.HasEverSynced,
            ["isStale"] = freshness.IsStale,
            ["consecutiveFailureCount"] = freshness.ConsecutiveFailureCount,
            ["offlineSessionLifetimeDays"] = _options.OfflineSessionLifetime.TotalDays
        };

        if (freshness.LastSuccessAt.HasValue)
        {
            data["lastSuccessAt"] = freshness.LastSuccessAt.Value;
        }

        if (freshness.Age.HasValue)
        {
            data["ageHours"] = Math.Round(freshness.Age.Value.TotalHours, 1);
        }

        if (freshness.LastError is not null)
        {
            data["lastError"] = freshness.LastError;
        }

        // Hiç senkron olmamış kutu "ölü" DEĞİL, provizyonu tamamlanmamış: buluta ulaşıp kendini
        // onarabilir. Sertifika kontrolündeki aynı ayrım — yanlış prosedürü tetiklememek için
        // (bkz. BranchBoxCertificateHealthCheck). Giriş yine de yapılamaz, ama bu kurulum
        // sırasının normal bir aşaması.
        if (!freshness.HasEverSynced || freshness.Age == null)
        {
            return HealthCheckResult.Degraded(
                "Kullanıcı listesi hiç indirilmedi; provizyon tamamlanana kadar giriş yapılamaz.",
                data: data);
        }

        if (freshness.Age.Value > _options.OfflineSessionLifetime)
        {
            return HealthCheckResult.Unhealthy(
                "Çevrimdışı oturum ömrü doldu; merkez bağlantısı kurulana kadar giriş yapılamaz.",
                data: data);
        }

        if (freshness.IsStale)
        {
            return HealthCheckResult.Degraded(
                "Kullanıcı listesi bayat; iptal edilen kullanıcılar henüz yansımamış olabilir.",
                data: data);
        }

        return HealthCheckResult.Healthy("Kullanıcı listesi güncel.", data);
    }
}
