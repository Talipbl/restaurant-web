using System;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Restaurant.BranchBox.Clock;
using Restaurant.Devices.Identity;
using Restaurant.Sync.Bootstrap;
using Restaurant.Sync.Outbox;
using Restaurant.Sync.Runtime;
using Volo.Abp.AspNetCore.Mvc;

namespace Restaurant.BranchBox.Controllers;

/// <summary>
/// Kutu LAN'ında çalışan SPA'nın bağlantı ve senkron durumunu sorguladığı uç nokta.
/// </summary>
[Route("api/branchbox/status")]
public class BranchBoxStatusController : AbpControllerBase
{
    private readonly ISyncCommandMetricsProvider _syncCommandMetricsProvider;
    private readonly ICatalogFreshnessProvider _catalogFreshnessProvider;
    private readonly IConfigurationFreshnessProvider _configurationFreshnessProvider;
    private readonly IDefinitionFreshnessProvider _definitionFreshnessProvider;
    private readonly IBranchBoxClock _clock;
    private readonly IBranchBoxIdentityStore _identityStore;
    private readonly IBootstrapProgressProvider _bootstrapProgressProvider;

    public BranchBoxStatusController(
        ISyncCommandMetricsProvider syncCommandMetricsProvider,
        ICatalogFreshnessProvider catalogFreshnessProvider,
        IConfigurationFreshnessProvider configurationFreshnessProvider,
        IDefinitionFreshnessProvider definitionFreshnessProvider,
        IBranchBoxClock clock,
        IBranchBoxIdentityStore identityStore,
        IBootstrapProgressProvider bootstrapProgressProvider)
    {
        _syncCommandMetricsProvider = syncCommandMetricsProvider;
        _catalogFreshnessProvider = catalogFreshnessProvider;
        _configurationFreshnessProvider = configurationFreshnessProvider;
        _definitionFreshnessProvider = definitionFreshnessProvider;
        _clock = clock;
        _identityStore = identityStore;
        _bootstrapProgressProvider = bootstrapProgressProvider;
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
        var configuration = await _configurationFreshnessProvider.GetAsync();
        var definition = await _definitionFreshnessProvider.GetAsync();
        var clockSnapshot = _clock.GetSnapshot();
        var identity = await _identityStore.ReadAsync(cancellationToken);

        var hasSyncError = !string.IsNullOrWhiteSpace(commandMetrics.LastError)
            || catalog.ConsecutiveFailureCount > 0
            || !string.IsNullOrWhiteSpace(catalog.LastError)
            || configuration.ConsecutiveFailureCount > 0
            || !string.IsNullOrWhiteSpace(configuration.LastError)
            || definition.ConsecutiveFailureCount > 0
            || !string.IsNullOrWhiteSpace(definition.LastError);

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
            ConfigurationVersion = configuration.ConfigurationVersion,
            ConfigurationHash = configuration.AppliedHash,
            ConfigurationLastSuccessAt = configuration.LastSuccessAt,
            IsConfigurationStale = configuration.IsStale,
            DefinitionVersion = definition.DefinitionVersion,
            DefinitionHash = definition.AppliedHash,
            DefinitionLastSuccessAt = definition.LastSuccessAt,
            IsDefinitionStale = definition.IsStale,
            BoxTime = clockSnapshot.BoxTime,
            LastError = commandMetrics.LastError
                ?? catalog.LastError
                ?? configuration.LastError
                ?? definition.LastError,
            ActivationPending = identity == null || identity.ActivationPending,
            Bootstrap = await _bootstrapProgressProvider.GetAsync(cancellationToken)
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

    /// <summary>bkz. REST-326 - uygulanmış yapılandırma snapshot'ının üretim anı.</summary>
    public DateTime? ConfigurationVersion { get; set; }

    /// <summary>
    /// Uygulanmış yapılandırmanın ÖZETİ. Kanal delta değil ayna taşıdığı için "elimde hangi
    /// sürüm var" sorusunun tek anlamlı cevabı budur; buluttakiyle doğrudan karşılaştırılır.
    /// </summary>
    public string? ConfigurationHash { get; set; }

    public DateTime? ConfigurationLastSuccessAt { get; set; }

    /// <summary>Yapılandırma eşiği aştı. UYARI üretir, satışı durdurmaz.</summary>
    public bool IsConfigurationStale { get; set; }

    /// <summary>REST-327 uygulanmış reçete/tanım snapshot'ının üretim anı.</summary>
    public DateTime? DefinitionVersion { get; set; }

    /// <summary>Uygulanmış reçete/tanım snapshot'ının SHA-256 özeti.</summary>
    public string? DefinitionHash { get; set; }

    public DateTime? DefinitionLastSuccessAt { get; set; }

    /// <summary>Tanım aynası eşiği aştı; uyarıdır, çevrimdışı satışı durdurmaz.</summary>
    public bool IsDefinitionStale { get; set; }

    /// <summary>Kutunun yerel güvenilir saati.</summary>
    public DateTime BoxTime { get; set; }

    /// <summary>Varsa son hata detayı.</summary>
    public string? LastError { get; set; }

    /// <summary>
    /// Kutu provizyonlandı ama şubenin yazma otoritesi henüz kutuda değil.
    /// True iken SPA satış ekranı yerine kurulum/aktarım durumunu göstermelidir; satış ve
    /// mutasyon uç noktalarının fiilen kapatılması ayrıca yapılır.
    /// </summary>
    public bool ActivationPending { get; set; }

    /// <summary>
    /// bkz. REST-319 - başlangıç aktarımının ilerlemesi. Kurulum ekranı "ne kadar kaldı"
    /// sorusunu buradan cevaplar; aktarım bitmişse alanlar tamamlanmış koşuyu gösterir.
    /// </summary>
    public BootstrapProgressDto Bootstrap { get; set; } = new();
}
