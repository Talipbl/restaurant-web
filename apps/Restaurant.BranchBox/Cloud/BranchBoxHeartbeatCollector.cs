using Restaurant.Devices.Bootstrap;
using Restaurant.Devices.Certificates;
using Restaurant.Devices.ChannelHealth;
using Restaurant.Devices.Entities;
using Restaurant.Devices.Enums;
using Restaurant.BranchBox.Security.Certificates;
using Restaurant.Devices.Runtime;
using Restaurant.Shared.Data;
using Restaurant.Sync.Bootstrap;
using Restaurant.Sync.Outbox;
using Restaurant.Sync.Runtime;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.MultiTenancy;
using Volo.Abp.Uow;

namespace Restaurant.BranchBox.Cloud;

public interface IBranchBoxHeartbeatCollector
{
    Task<BranchBoxHeartbeatSnapshot> CollectAsync(
        string? lastCloudError,
        string credential,
        CancellationToken cancellationToken = default);
}

public sealed class BranchBoxHeartbeatCollector : IBranchBoxHeartbeatCollector
{
    private readonly IQueueDepthProvider _queueDepthProvider;
    private readonly ICatalogFreshnessProvider _catalogFreshnessProvider;
    private readonly IBranchBoxClock _clock;
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly BranchBoxOptions _boxOptions;
    private readonly ILogger<BranchBoxHeartbeatCollector> _logger;
    private readonly IReadOnlyList<IBranchBoxHeartbeatChannelContributor> _channelContributors;
    private readonly IBranchBoxLanAddressResolver _lanAddressResolver;
    private readonly IConfiguration _configuration;

    public BranchBoxHeartbeatCollector(
        IQueueDepthProvider queueDepthProvider,
        ICatalogFreshnessProvider catalogFreshnessProvider,
        IBranchBoxClock clock,
        IServiceScopeFactory scopeFactory,
        Microsoft.Extensions.Options.IOptions<BranchBoxOptions> boxOptions,
        ILogger<BranchBoxHeartbeatCollector> logger,
        IEnumerable<IBranchBoxHeartbeatChannelContributor> channelContributors,
        IBranchBoxLanAddressResolver lanAddressResolver,
        IConfiguration configuration)
    {
        _queueDepthProvider = queueDepthProvider;
        _catalogFreshnessProvider = catalogFreshnessProvider;
        _clock = clock;
        _scopeFactory = scopeFactory;
        _boxOptions = boxOptions.Value;
        _logger = logger;
        _channelContributors = channelContributors.ToList();
        _lanAddressResolver = lanAddressResolver;
        _configuration = configuration;
    }

    public async Task<BranchBoxHeartbeatSnapshot> CollectAsync(
        string? lastCloudError,
        string credential,
        CancellationToken cancellationToken = default)
    {
        var errors = new List<string>();
        var queueDepth = 0;
        var terminalCount = 0;
        var terminalClockWarningCount = 0;
        CatalogFreshnessDto? catalog = null;
        BranchBoxBootstrapTelemetry? bootstrap = null;

        try
        {
            queueDepth = await _queueDepthProvider.GetQueueDepthAsync();
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            errors.Add("Cihaz kuyruğu okunamadı");
            _logger.LogWarning("Heartbeat için cihaz kuyruğu okunamadı: {ExceptionType}", exception.GetType().Name);
        }

        try
        {
            (terminalCount, terminalClockWarningCount) = await GetTerminalMetricsAsync();
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            errors.Add("Terminal sayısı okunamadı");
            _logger.LogWarning("Heartbeat için terminal sayısı okunamadı: {ExceptionType}", exception.GetType().Name);
        }

        try
        {
            catalog = await _catalogFreshnessProvider.GetAsync();
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            errors.Add("Katalog sağlığı okunamadı");
            _logger.LogWarning("Heartbeat için katalog sağlığı okunamadı: {ExceptionType}", exception.GetType().Name);
        }

        try
        {
            bootstrap = await GetBootstrapTelemetryAsync(cancellationToken);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            errors.Add("Başlangıç aktarımı ilerlemesi okunamadı");
            _logger.LogWarning("Heartbeat için aktarım ilerlemesi okunamadı: {ExceptionType}", exception.GetType().Name);
        }

        AddSanitized(errors, catalog?.LastError, credential);
        AddSanitized(errors, lastCloudError, credential);

        var channels = await CollectChannelsAsync(credential, cancellationToken);
        var (lanAddresses, lanPort) = GetLanEndpoint();

        var clock = _clock.GetSnapshot();
        return new BranchBoxHeartbeatSnapshot
        {
            QueueDepth = Math.Max(0, queueDepth),
            TerminalCount = Math.Max(0, terminalCount),
            CatalogVersion = catalog?.CatalogVersion,
            CatalogLastSuccessAt = catalog?.LastSuccessAt,
            CatalogLastAttemptAt = catalog?.LastAttemptAt,
            CatalogAgeSeconds = catalog?.Age is { } age
                ? Math.Max(0, (long)age.TotalSeconds)
                : null,
            IsCatalogStale = catalog?.IsStale ?? true,
            CatalogConsecutiveFailureCount = Math.Max(0, catalog?.ConsecutiveFailureCount ?? 0),
            // Kutu buluta komut göndermez; alanlar kablo sözleşmesi ve bulut ekranı değişmesin diye sabit gider.
            PendingSyncCommandCount = 0,
            OldestPendingSyncCommandAgeSeconds = null,
            DeadLetteredSyncCommandCount = 0,
            LastCommandSyncSuccessAt = null,
            BoxTime = clock.BoxTime,
            ClockStatus = clock.Status,
            ClockLastSynchronizedAt = clock.LastSynchronizedAt,
            ClockDriftMilliseconds = clock.DriftMilliseconds,
            ClockRoundTripMilliseconds = clock.RoundTripMilliseconds,
            ClockBackwardJumpCount = clock.BackwardJumpCount,
            ClockLastBackwardJumpAt = clock.LastBackwardJumpAt,
            TerminalClockWarningCount = Math.Max(0, terminalClockWarningCount),
            Bootstrap = bootstrap,
            Channels = channels,
            LanAddresses = lanAddresses,
            LanPort = lanPort,
            LastErrorSummary = errors.Count == 0 ? null : Truncate(string.Join("; ", errors), 1024)
        };
    }

    /// <summary>
    /// Kanal raporlarını toplar. Bir katkıcının istisnası öteki kanalları
    /// DÜŞÜRMEZ: o kanal "okunamadı" koduyla raporlanır, geri kalanlar normal gider.
    ///
    /// <para>
    /// Hata metni burada, tek yerde maskelenir ve korelasyon kimliği alır. Ham metin yalnız
    /// kutunun günlüğüne, kimlik değiştiğinde bir kez yazılır — heartbeat her turda aynı hatayı
    /// günlüğe dökmesin.
    /// </para>
    /// </summary>
    private async Task<IReadOnlyList<BranchBoxChannelReport>> CollectChannelsAsync(
        string credential,
        CancellationToken cancellationToken)
    {
        var reports = new List<BranchBoxChannelReport>(_channelContributors.Count);

        foreach (var contributor in _channelContributors)
        {
            BranchBoxChannelReport? report;
            try
            {
                report = await contributor.CollectAsync(cancellationToken);
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                _logger.LogWarning(
                    "Heartbeat için {Channel} kanalı okunamadı: {ExceptionType}",
                    contributor.Channel,
                    exception.GetType().Name);
                report = new BranchBoxChannelReport
                {
                    Channel = contributor.Channel,
                    CapabilityVersion = 1,
                    ErrorCode = BranchBoxChannelErrorCodes.CollectFailed(contributor.Channel)
                };
            }

            if (report == null)
            {
                continue;
            }

            report.Channel = contributor.Channel;
            if (!string.IsNullOrWhiteSpace(report.ErrorSummary))
            {
                var raw = report.ErrorSummary;
                report.CorrelationId ??= BranchBoxHeartbeatSanitizer.CreateCorrelationId(report.Channel, raw);
                report.ErrorSummary = BranchBoxHeartbeatSanitizer.Sanitize(raw, credential);
                LogChannelErrorOnce(report.Channel, report.CorrelationId, raw, credential);
            }

            reports.Add(report);
        }

        return reports;
    }

    private static readonly System.Collections.Concurrent.ConcurrentDictionary<BranchBoxChannel, string?>
        LastLoggedCorrelation = new();

    private void LogChannelErrorOnce(BranchBoxChannel channel, string? correlationId, string raw, string credential)
    {
        if (LastLoggedCorrelation.TryGetValue(channel, out var previous) && previous == correlationId)
        {
            return;
        }

        LastLoggedCorrelation[channel] = correlationId;
        _logger.LogWarning(
            "Kanal hatası {Channel} [{CorrelationId}]: {Error}",
            channel,
            correlationId,
            raw.Replace(credential, "[SECRET]", StringComparison.Ordinal));
    }

    /// <summary>
    /// Başlangıç aktarımının ilerlemesini heartbeat'e ekler; bulut aktarım sürerken ilerlemeyi
    /// buradan görür.
    ///
    /// <para>
    /// <b>Kendi scope'unda okunuyor:</b> <c>BootstrapProgressProvider</c> repository'ye dokunuyor
    /// ve koşu kaydı <c>IMultiOrganizationUnit</c> filtresine tabi. Heartbeat bir arka plan
    /// worker'ından çağrılıyor, yani ortamda ne kiracı ne şube var — değiştirilmezse sorgu
    /// filtreye takılıp koşuyu HİÇ bulamaz ve ilerleme sessizce sıfır görünürdü
    /// (<c>GetTerminalMetricsAsync</c> ile aynı desen).
    /// </para>
    /// </summary>
    private async Task<BranchBoxBootstrapTelemetry?> GetBootstrapTelemetryAsync(
        CancellationToken cancellationToken)
    {
        using var scope = _scopeFactory.CreateScope();
        var provider = scope.ServiceProvider;
        var currentTenant = provider.GetRequiredService<ICurrentTenant>();
        var currentOu = provider.GetRequiredService<ICurrentOrganizationUnit>();
        var uowManager = provider.GetRequiredService<IUnitOfWorkManager>();

        BootstrapProgressDto progress;

        using (currentTenant.Change(_boxOptions.TenantId))
        {
            currentOu.Change(_boxOptions.OrganizationUnitId);
            using var uow = uowManager.Begin(requiresNew: true);
            progress = await provider
                .GetRequiredService<IBootstrapProgressProvider>()
                .GetAsync(cancellationToken);
            await uow.CompleteAsync();
        }

        // Kutuda hiç koşu yoksa alan HİÇ GÖNDERİLMEZ: "koşu yok" ile "sıfır ilerleme" farklı
        // şeyler ve bulutta en son bilinen ilerlemenin üzerine sıfır yazmak yanıltıcı olurdu.
        if (!progress.HasRun)
        {
            return null;
        }

        return new BranchBoxBootstrapTelemetry
        {
            PackageId = progress.PackageId,
            RunStatus = MapRunStatus(progress.Status),
            AppliedSectionCount = Math.Max(0, progress.AppliedSectionCount),
            AppliedRecordCount = Math.Max(0, progress.AppliedRecordCount),
            CurrentSectionName = progress.CurrentSectionName,
            StartedAt = progress.StartedAt,
            LastAppliedAt = progress.LastAppliedAt,
            FinalWatermark = progress.FinalWatermark,
            FailureCode = progress.FailureCode
        };
    }

    /// <summary>
    /// Sync modülünün koşu durumu, Devices modülünün karşılığına çevrilir: Devices, Sync'i
    /// bilmez. Tanınmayan bir değer sessizce <c>null</c>'a düşmez — bulut "durum bilinmiyor"
    /// ile "koşu yok"u ayırt edemezdi; bu yüzden bilinmeyen değer istisnayla yakalanır ve
    /// çağıran onu hata özetine yazar.
    /// </summary>
    private static BranchBoxBootstrapRunStatus? MapRunStatus(BootstrapRunStatus? status) =>
        status switch
        {
            null => null,
            BootstrapRunStatus.Running => BranchBoxBootstrapRunStatus.Running,
            BootstrapRunStatus.Completed => BranchBoxBootstrapRunStatus.Completed,
            BootstrapRunStatus.Failed => BranchBoxBootstrapRunStatus.Failed,
            _ => throw new ArgumentOutOfRangeException(nameof(status), status, "Bilinmeyen aktarım koşu durumu.")
        };

    private async Task<(int Count, int ClockWarningCount)> GetTerminalMetricsAsync()
    {
        using var scope = _scopeFactory.CreateScope();
        var provider = scope.ServiceProvider;
        var currentTenant = provider.GetRequiredService<ICurrentTenant>();
        var currentOu = provider.GetRequiredService<ICurrentOrganizationUnit>();
        var uowManager = provider.GetRequiredService<IUnitOfWorkManager>();

        using (currentTenant.Change(_boxOptions.TenantId))
        {
            currentOu.Change(_boxOptions.OrganizationUnitId);
            using var uow = uowManager.Begin(requiresNew: true);
            var repository = provider.GetRequiredService<IRepository<HardwareTerminal, Guid>>();
            var count = await repository.CountAsync(x =>
                x.OrganizationUnitId == _boxOptions.OrganizationUnitId && x.IsEnabled);
            var warningCount = await repository.CountAsync(x =>
                x.OrganizationUnitId == _boxOptions.OrganizationUnitId && x.IsEnabled && x.IsClockSkewed);
            await uow.CompleteAsync();
            return (checked((int)count), checked((int)warningCount));
        }
    }

    /// <summary>
    /// Terminallerin bağlanacağı adres ve port. Port, Kestrel'in HTTPS ucundan okunur; kurulum betiği
    /// bu ucu LAN portundan üretir. Ağ arayüzü okunamazsa heartbeat düşmez, alan boş gider.
    /// </summary>
    private const int DefaultLanPort = 8443;

    private (IReadOnlyList<string>? Addresses, int? Port) GetLanEndpoint()
    {
        IReadOnlyList<string>? addresses = null;
        try
        {
            addresses = _lanAddressResolver.ResolveAll()
                .Take(BranchBoxCertificateConsts.MaxReportedLanAddressCount)
                .ToList();
        }
        catch (Exception exception)
        {
            _logger.LogWarning("Heartbeat için yerel ağ adresi okunamadı: {ExceptionType}", exception.GetType().Name);
        }

        var url = _configuration["Kestrel:Endpoints:Https:Url"]?
            .Replace("://*:", "://localhost:", StringComparison.Ordinal)
            .Replace("://+:", "://localhost:", StringComparison.Ordinal);
        int? port = Uri.TryCreate(url, UriKind.Absolute, out var uri) && uri.Port > 0 ? uri.Port : DefaultLanPort;

        return (addresses, port);
    }

    private static void AddSanitized(ICollection<string> errors, string? value, string credential)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return;
        }

        var sanitized = value.Replace(credential, "[SECRET]", StringComparison.Ordinal);
        errors.Add(Truncate(sanitized, 512));
    }

    private static string Truncate(string value, int maximumLength) =>
        value.Length <= maximumLength ? value : value[..maximumLength];
}

public sealed class BranchBoxHeartbeatSnapshot
{
    public int QueueDepth { get; init; }
    public int TerminalCount { get; init; }
    public DateTime? CatalogVersion { get; init; }
    public DateTime? CatalogLastSuccessAt { get; init; }
    public DateTime? CatalogLastAttemptAt { get; init; }
    public long? CatalogAgeSeconds { get; init; }
    public bool IsCatalogStale { get; init; }
    public int CatalogConsecutiveFailureCount { get; init; }
    public int PendingSyncCommandCount { get; init; }
    public long? OldestPendingSyncCommandAgeSeconds { get; init; }
    public int DeadLetteredSyncCommandCount { get; init; }
    public DateTime? LastCommandSyncSuccessAt { get; init; }
    public DateTime BoxTime { get; init; }
    public Restaurant.Devices.Enums.BranchBoxClockStatus ClockStatus { get; init; }
    public DateTime? ClockLastSynchronizedAt { get; init; }
    public long? ClockDriftMilliseconds { get; init; }
    public long? ClockRoundTripMilliseconds { get; init; }
    public int ClockBackwardJumpCount { get; init; }
    public DateTime? ClockLastBackwardJumpAt { get; init; }
    public int TerminalClockWarningCount { get; init; }

    /// <summary>Kutuda hiç aktarım koşusu yoksa <c>null</c>.</summary>
    public BranchBoxBootstrapTelemetry? Bootstrap { get; init; }

    /// <summary>Kanal raporları; hata özetleri maskelenmiş.</summary>
    public IReadOnlyList<BranchBoxChannelReport> Channels { get; init; } = [];

    /// <summary>Terminal adresi için yerel ağ IPv4 adresleri; okunamazsa <c>null</c> (bulut bilinen adresi korur).</summary>
    public IReadOnlyList<string>? LanAddresses { get; init; }

    public int? LanPort { get; init; }

    public string? LastErrorSummary { get; init; }
}
