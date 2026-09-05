using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace Restaurant.BranchBox.Security;

/// <summary>
/// bkz. REST-307 - LAN sertifikasının durumunu health ucuna taşır.
///
/// <b>Sertifikasızlık kutuyu "unhealthy" YAPMAZ, "degraded" yapar.</b> Ayrım kasıtlı: health ucu
/// izlemenin kutuyu ayırt etme aracıdır (bkz. ADR → "internet yok" ile "kutuya ulaşılamıyor"
/// farklı prosedür tetikler). Sertifikasız kutu hâlâ çalışıyor, buluta ulaşıyor ve sertifikasını
/// indirip kendini onarabiliyor; onu "ölü" ilan etmek yanlış prosedürü tetiklerdi. Süresi dolmuş
/// sertifika ise şubeyi fiilen durdurur — o da degraded değil, unhealthy'dir.
/// </summary>
public sealed class BranchBoxCertificateHealthCheck : IHealthCheck
{
    private readonly BranchBoxCertificateProvider _provider;

    public BranchBoxCertificateHealthCheck(BranchBoxCertificateProvider provider)
    {
        _provider = provider;
    }

    public Task<HealthCheckResult> CheckHealthAsync(
        HealthCheckContext context,
        CancellationToken cancellationToken = default)
    {
        var status = _provider.GetStatus(DateTime.UtcNow);

        var data = new Dictionary<string, object>
        {
            ["state"] = status.State.ToString(),
            ["canServeTls"] = status.CanServeTls
        };

        if (status.Subject is not null)
        {
            data["subject"] = status.Subject;
        }

        if (status.NotAfterUtc.HasValue)
        {
            data["notAfterUtc"] = status.NotAfterUtc.Value;
            data["daysUntilExpiry"] = status.DaysUntilExpiry!.Value;
        }

        if (status.Detail is not null)
        {
            data["detail"] = status.Detail;
        }

        var result = status.State switch
        {
            BranchBoxCertificateState.Valid =>
                HealthCheckResult.Healthy("LAN sertifikası geçerli.", data),

            BranchBoxCertificateState.ExpiringSoon =>
                HealthCheckResult.Degraded(
                    $"LAN sertifikasının bitmesine {status.DaysUntilExpiry} gün kaldı; yenileme gecikmiş olabilir.",
                    data: data),

            // Süresi dolmuş sertifikayı tarayıcılar reddeder: hiçbir terminal bağlanamaz.
            BranchBoxCertificateState.Expired =>
                HealthCheckResult.Unhealthy("LAN sertifikasının süresi doldu; terminaller bağlanamaz.", data: data),

            // Kutu ayakta ve kendini onarabilir; "ölü" değil.
            _ => HealthCheckResult.Degraded(
                status.Detail ?? "LAN sertifikası kullanılamıyor.",
                data: data)
        };

        return Task.FromResult(result);
    }
}
