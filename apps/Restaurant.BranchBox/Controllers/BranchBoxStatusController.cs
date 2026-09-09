using System;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Restaurant.BranchBox.Clock;
using Restaurant.Sync.Outbox;
using Restaurant.Sync.Runtime;
using Volo.Abp.AspNetCore.Mvc;

namespace Restaurant.BranchBox.Controllers;

/// <summary>
/// bkz. FED-180 &amp; REST-312 - Kutu LAN'ında çalışan SPA'nın bağlantı ve senkron durumunu sorguladığı uç nokta.
///
/// <para>
/// Anonim erişime açıktır: kasiyer giriş yapmadan önce de kutunun bağlantı durumunu
/// görebilmelidir (örn. internet kesikken PIN ile giriş yapılabilir).
/// </para>
/// </summary>
[Route("api/branchbox/status")]
public class BranchBoxStatusController : AbpControllerBase
{
    private readonly ISyncCommandMetricsProvider _syncCommandMetricsProvider;
    private readonly ICatalogFreshnessProvider _catalogFreshnessProvider;
    private readonly IBranchBoxClock _clock;

    public BranchBoxStatusController(
        ISyncCommandMetricsProvider syncCommandMetricsProvider,
        ICatalogFreshnessProvider catalogFreshnessProvider,
        IBranchBoxClock clock)
    {
        _syncCommandMetricsProvider = syncCommandMetricsProvider;
        _catalogFreshnessProvider = catalogFreshnessProvider;
        _clock = clock;
    }

    /// <summary>
    /// Kutu outbox kuyruğu, katalog tazeliği ve yerel saat durumunu döner.
    /// </summary>
    [HttpGet]
    [AllowAnonymous]
    public async Task<BranchBoxStatusDto> GetStatusAsync(CancellationToken cancellationToken = default)
    {
        var commandMetrics = await _syncCommandMetricsProvider.GetAsync(cancellationToken);
        var catalog = await _catalogFreshnessProvider.GetAsync();
        var clockSnapshot = _clock.GetSnapshot();

        var hasSyncError = !string.IsNullOrWhiteSpace(commandMetrics.LastError)
            || catalog.ConsecutiveFailureCount > 0
            || !string.IsNullOrWhiteSpace(catalog.LastError);

        var isCloudConnected = !hasSyncError;

        var catalogAgeSeconds = catalog.Age is { } age
            ? Math.Max(0, (long)age.TotalSeconds)
            : (long?)null;

        return new BranchBoxStatusDto
        {
            IsCloudConnected = isCloudConnected,
            PendingCommandCount = Math.Max(0, commandMetrics.PendingCount),
            OldestPendingCommandAgeSeconds = commandMetrics.OldestPendingAgeSeconds,
            DeadLetteredCommandCount = Math.Max(0, commandMetrics.DeadLetteredCount),
            LastCommandSyncSuccessAt = commandMetrics.LastSuccessAt,
            CatalogVersion = catalog.CatalogVersion,
            CatalogAgeSeconds = catalogAgeSeconds,
            IsCatalogStale = catalog.IsStale,
            CatalogLastSuccessAt = catalog.LastSuccessAt,
            BoxTime = clockSnapshot.BoxTime,
            LastError = commandMetrics.LastError ?? catalog.LastError
        };
    }
}

public class BranchBoxStatusDto
{
    /// <summary>Bulut ile son iletişim denemelerinin başarılı olup olmadığı.</summary>
    public bool IsCloudConnected { get; set; }

    /// <summary>Buluta henüz iletilmemiş outbox komut sayısı.</summary>
    public int PendingCommandCount { get; set; }

    /// <summary>En eski bekleyen komutun saniye cinsinden yaşı.</summary>
    public long? OldestPendingCommandAgeSeconds { get; set; }

    /// <summary>Hata limitini aşıp dead-letter'a düşen komut sayısı.</summary>
    public int DeadLetteredCommandCount { get; set; }

    /// <summary>Son başarılı komut senkronu zamanı.</summary>
    public DateTime? LastCommandSyncSuccessAt { get; set; }

    /// <summary>Kutudaki aktif katalog versiyonu damgası.</summary>
    public DateTime? CatalogVersion { get; set; }

    /// <summary>Kataloğun son güncellenmesinden bu yana geçen saniye.</summary>
    public long? CatalogAgeSeconds { get; set; }

    /// <summary>Kataloğun bayat olup olmadığı (uyarı üretir, satışı durdurmaz).</summary>
    public bool IsCatalogStale { get; set; }

    /// <summary>Kataloğun son başarılı senkron zamanı.</summary>
    public DateTime? CatalogLastSuccessAt { get; set; }

    /// <summary>Kutunun yerel güvenilir saati.</summary>
    public DateTime BoxTime { get; set; }

    /// <summary>Varsa son hata detayı.</summary>
    public string? LastError { get; set; }
}
