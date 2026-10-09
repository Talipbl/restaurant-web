using Microsoft.Extensions.Options;
using Restaurant.Devices.ChannelHealth;
using Restaurant.Shared.Data;
using Restaurant.Sync.Bootstrap;
using Restaurant.Sync.BranchCommands;
using Restaurant.Sync.Events;
using Restaurant.Sync;
using Restaurant.Sync.Outbox;
using Restaurant.Sync.Runtime;
using System.Globalization;
using Volo.Abp.MultiTenancy;
using Volo.Abp.Timing;
using Volo.Abp.Uow;

namespace Restaurant.BranchBox.Cloud;

/// <summary>
/// Heartbeat'in TEK bir kanal raporunu üreten katkıcı.
/// <para>
/// Toplayıcıyı (<see cref="BranchBoxHeartbeatCollector"/>) her kanal için büyütmek yerine
/// kanal başına katkıcı: yeni kanal (ör. yazılım ya da sertifika kanalı) toplayıcıya
/// dokunmadan eklenir. Katkıcı yalnız OLGU üretir; hata metnini maskeleme ve korelasyon
/// kimliği toplayıcıda, tek yerde yapılır.
/// </para>
///
/// <para>
/// <c>null</c> dönmek "bu kanal için söyleyecek bir şeyim yok" demektir (ör. kutuda hiç
/// aktarım koşusu yok) ve bulutta <c>Unknown</c> görünür — sıfır ilerleme göndermekle aynı şey değildir.
/// </para>
/// </summary>
public interface IBranchBoxHeartbeatChannelContributor
{
    BranchBoxChannel Channel { get; }

    Task<BranchBoxChannelReport?> CollectAsync(CancellationToken cancellationToken);
}

/// <summary>Kanal katkıcılarının ortak rapor sürümü. Rapor şekli değişirse artırılır.</summary>
internal static class BranchBoxChannelCapability
{
    public const int Current = 1;

    public static long? ToSeconds(TimeSpan? value) =>
        value is { } age ? Math.Max(0, (long)age.TotalSeconds) : null;

    /// <summary>Bellekteki sayaç (long) rapor alanına (int) sığdırılır.</summary>
    public static int ToCount(long value) => (int)Math.Clamp(value, 0, int.MaxValue);
}

public sealed class CatalogChannelContributor : IBranchBoxHeartbeatChannelContributor
{
    private readonly ICatalogFreshnessProvider _provider;
    private readonly DownstreamChannelStatus _channelStatus;

    public CatalogChannelContributor(ICatalogFreshnessProvider provider, DownstreamChannelStatus channelStatus)
    {
        _provider = provider;
        _channelStatus = channelStatus;
    }

    public BranchBoxChannel Channel => BranchBoxChannel.Catalog;

    public async Task<BranchBoxChannelReport?> CollectAsync(CancellationToken cancellationToken)
    {
        var freshness = await _provider.GetAsync();
        var isFailing = freshness.ConsecutiveFailureCount > 0;
        var status = _channelStatus.Get(Channel);

        return new BranchBoxChannelReport
        {
            Channel = Channel,
            CapabilityVersion = BranchBoxChannelCapability.Current,
            SkippedRecordCount = BranchBoxChannelCapability.ToCount(status.SkippedRecordCount),
            UnknownEnumRecordCount = BranchBoxChannelCapability.ToCount(status.UnknownEnumRecordCount),
            AppliedVersion = freshness.CatalogVersion?.ToString("O", CultureInfo.InvariantCulture),
            AppliedSequence = freshness.LastAppliedSequence,
            Generation = freshness.FeedGeneration,
            LastAttemptAt = freshness.LastAttemptAt,
            LastSuccessAt = freshness.LastSuccessAt,
            AgeSeconds = BranchBoxChannelCapability.ToSeconds(freshness.Age),
            ConsecutiveFailureCount = freshness.ConsecutiveFailureCount,
            ErrorCode = isFailing ? BranchBoxChannelErrorCodes.SyncFailed(Channel) : null,
            ErrorSummary = isFailing ? freshness.LastError : null
        };
    }
}

public sealed class IdentityChannelContributor : IBranchBoxHeartbeatChannelContributor
{
    private readonly IIdentityFreshnessProvider _provider;
    private readonly DownstreamChannelStatus _channelStatus;

    public IdentityChannelContributor(IIdentityFreshnessProvider provider, DownstreamChannelStatus channelStatus)
    {
        _provider = provider;
        _channelStatus = channelStatus;
    }

    public BranchBoxChannel Channel => BranchBoxChannel.Identity;

    public async Task<BranchBoxChannelReport?> CollectAsync(CancellationToken cancellationToken)
    {
        var freshness = await _provider.GetAsync();
        var isFailing = freshness.ConsecutiveFailureCount > 0;
        var status = _channelStatus.Get(Channel);

        return new BranchBoxChannelReport
        {
            Channel = Channel,
            CapabilityVersion = BranchBoxChannelCapability.Current,
            SkippedRecordCount = BranchBoxChannelCapability.ToCount(status.SkippedRecordCount),
            UnknownEnumRecordCount = BranchBoxChannelCapability.ToCount(status.UnknownEnumRecordCount),
            AppliedVersion = freshness.IdentityVersion?.ToString("O", CultureInfo.InvariantCulture),
            AppliedSequence = freshness.LastAppliedSequence,
            Generation = freshness.FeedGeneration,
            LastAttemptAt = freshness.LastAttemptAt,
            LastSuccessAt = freshness.LastSuccessAt,
            AgeSeconds = BranchBoxChannelCapability.ToSeconds(freshness.Age),
            ConsecutiveFailureCount = freshness.ConsecutiveFailureCount,
            ErrorCode = isFailing ? BranchBoxChannelErrorCodes.SyncFailed(Channel) : null,
            ErrorSummary = isFailing ? freshness.LastError : null
        };
    }
}

/// <summary>
/// Ayna kanal: "uygulanan sürüm" içerik özetidir. Bulut bunu KENDİ sunduğu özetle karşılaştırır;
/// kutu hedef bildirmez.
/// </summary>
public sealed class ConfigurationChannelContributor : IBranchBoxHeartbeatChannelContributor
{
    private readonly IConfigurationFreshnessProvider _provider;
    private readonly DownstreamChannelStatus _channelStatus;

    public ConfigurationChannelContributor(
        IConfigurationFreshnessProvider provider, DownstreamChannelStatus channelStatus)
    {
        _provider = provider;
        _channelStatus = channelStatus;
    }

    public BranchBoxChannel Channel => BranchBoxChannel.Configuration;

    public async Task<BranchBoxChannelReport?> CollectAsync(CancellationToken cancellationToken)
    {
        var freshness = await _provider.GetAsync();
        var isFailing = freshness.ConsecutiveFailureCount > 0;
        var isBoxOutdated = _channelStatus.Get(Channel).IsBoxOutdated;

        return new BranchBoxChannelReport
        {
            Channel = Channel,
            CapabilityVersion = BranchBoxChannelCapability.Current,
            AppliedVersion = freshness.AppliedHash,
            LastAttemptAt = freshness.LastAttemptAt,
            LastSuccessAt = freshness.LastSuccessAt,
            AgeSeconds = BranchBoxChannelCapability.ToSeconds(freshness.Age),
            ConsecutiveFailureCount = freshness.ConsecutiveFailureCount,
            ErrorCode = isBoxOutdated
                ? SyncErrorCodes.ProtocolBoxOutdated
                : isFailing ? BranchBoxChannelErrorCodes.SyncFailed(Channel) : null,
            ErrorSummary = isFailing ? freshness.LastError : null
        };
    }
}

public sealed class DefinitionsChannelContributor : IBranchBoxHeartbeatChannelContributor
{
    private readonly IDefinitionFreshnessProvider _provider;
    private readonly DownstreamChannelStatus _channelStatus;

    public DefinitionsChannelContributor(
        IDefinitionFreshnessProvider provider, DownstreamChannelStatus channelStatus)
    {
        _provider = provider;
        _channelStatus = channelStatus;
    }

    public BranchBoxChannel Channel => BranchBoxChannel.Definitions;

    public async Task<BranchBoxChannelReport?> CollectAsync(CancellationToken cancellationToken)
    {
        var freshness = await _provider.GetAsync();
        var isFailing = freshness.ConsecutiveFailureCount > 0;
        var status = _channelStatus.Get(Channel);

        return new BranchBoxChannelReport
        {
            Channel = Channel,
            CapabilityVersion = BranchBoxChannelCapability.Current,
            AppliedVersion = freshness.AppliedHash,
            LastAttemptAt = freshness.LastAttemptAt,
            LastSuccessAt = freshness.LastSuccessAt,
            AgeSeconds = BranchBoxChannelCapability.ToSeconds(freshness.Age),
            ConsecutiveFailureCount = freshness.ConsecutiveFailureCount,
            ErrorCode = status.IsBoxOutdated
                ? SyncErrorCodes.ProtocolBoxOutdated
                : isFailing ? BranchBoxChannelErrorCodes.SyncFailed(Channel) : null,
            ErrorSummary = isFailing ? freshness.LastError : null,
            SkippedRecordCount = BranchBoxChannelCapability.ToCount(status.SkippedRecordCount),
            UnknownEnumRecordCount = BranchBoxChannelCapability.ToCount(status.UnknownEnumRecordCount)
        };
    }
}

/// <summary>
/// Stok komutları İKİ yönlü tek kanal olarak raporlanır: kutudan buluta outbox ve buluttan
/// kutuya envanter komutu inbox'ı. Operatörün sorusu "şubenin stok hareketleri akıyor mu"dur;
/// yönü ayrı ayrı sormak ekranı ikiye bölerdi. Kendiliğinden düzelmeyen iş (outbox dead-letter
/// + inbox elle müdahale) dead-letter olarak toplanır.
///
/// <para>
/// Kutudan buluta giden olay outbox'ı da bu kanalda sayılır: aynı yön, aynı soru. Kalıcı retle
/// durmuş olay akışı dead-letter'a eklenir. Olay hattı kapalıyken olay outbox'ı boştur ve kanal
/// değişmez.
/// </para>
/// </summary>
public sealed class StockCommandsChannelContributor : IBranchBoxHeartbeatChannelContributor
{
    private readonly ISyncCommandMetricsProvider _outboxMetrics;
    private readonly ISyncEventMetricsProvider _eventMetrics;
    private readonly IBranchCommandInboxMetricsProvider _inboxMetrics;
    private readonly DownstreamChannelStatus _channelStatus;

    public StockCommandsChannelContributor(
        ISyncCommandMetricsProvider outboxMetrics,
        ISyncEventMetricsProvider eventMetrics,
        IBranchCommandInboxMetricsProvider inboxMetrics,
        DownstreamChannelStatus channelStatus)
    {
        _outboxMetrics = outboxMetrics;
        _eventMetrics = eventMetrics;
        _inboxMetrics = inboxMetrics;
        _channelStatus = channelStatus;
    }

    public BranchBoxChannel Channel => BranchBoxChannel.StockCommands;

    public async Task<BranchBoxChannelReport?> CollectAsync(CancellationToken cancellationToken)
    {
        var outbox = await _outboxMetrics.GetAsync(cancellationToken);
        var events = await _eventMetrics.GetAsync(cancellationToken);
        var inbox = await _inboxMetrics.GetAsync(cancellationToken);
        var outboxError = outbox.LastError ?? events.LastError;

        // Kutu merkez komutlarını hiç çekemiyorsa, işlenen tek tek komutların hatasından önce bu söylenir.
        var errorCode = _channelStatus.Get(Channel).IsBoxOutdated
            ? SyncErrorCodes.ProtocolBoxOutdated
            : inbox.LastErrorCode
                ?? (outboxError != null ? BranchBoxChannelErrorCodes.SyncFailed(Channel) : null);

        return new BranchBoxChannelReport
        {
            Channel = Channel,
            CapabilityVersion = BranchBoxChannelCapability.Current,
            LastSuccessAt = Max(Max(outbox.LastSuccessAt, events.LastSuccessAt), inbox.LastCompletedAt),
            PendingCount = outbox.PendingCount + events.PendingCount + inbox.PendingCount,
            OldestPendingAgeSeconds = Max(Max(outbox.OldestPendingAgeSeconds, events.OldestPendingAgeSeconds), inbox.OldestPendingAgeSeconds),
            DeadLetterCount = outbox.DeadLetteredCount + events.RejectedStreamCount + inbox.ManualInterventionCount,
            ErrorCode = errorCode,
            ErrorSummary = outboxError
        };
    }

    private static T? Max<T>(T? left, T? right) where T : struct, IComparable<T> =>
        left is null ? right : right is null ? left : left.Value.CompareTo(right.Value) >= 0 ? left : right;
}

/// <summary>
/// Başlangıç aktarımı / kurtarma. Kendi scope'unda kiracı + şube bağlamıyla okunur: koşu kaydı
/// <c>IMultiOrganizationUnit</c> filtresine tabi ve heartbeat worker'ında ortamda şube yoktur.
/// </summary>
public sealed class BootstrapRecoveryChannelContributor : IBranchBoxHeartbeatChannelContributor
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly BranchBoxOptions _boxOptions;
    private readonly IClock _clock;

    public BootstrapRecoveryChannelContributor(
        IServiceScopeFactory scopeFactory,
        IOptions<BranchBoxOptions> boxOptions,
        IClock clock)
    {
        _scopeFactory = scopeFactory;
        _boxOptions = boxOptions.Value;
        _clock = clock;
    }

    public BranchBoxChannel Channel => BranchBoxChannel.BootstrapRecovery;

    public async Task<BranchBoxChannelReport?> CollectAsync(CancellationToken cancellationToken)
    {
        BootstrapProgressDto progress;

        using (var scope = _scopeFactory.CreateScope())
        {
            var provider = scope.ServiceProvider;
            using (provider.GetRequiredService<ICurrentTenant>().Change(_boxOptions.TenantId))
            {
                provider.GetRequiredService<ICurrentOrganizationUnit>().Change(_boxOptions.OrganizationUnitId);
                using var uow = provider.GetRequiredService<IUnitOfWorkManager>().Begin(requiresNew: true);
                progress = await provider.GetRequiredService<IBootstrapProgressProvider>().GetAsync(cancellationToken);
                await uow.CompleteAsync(cancellationToken);
            }
        }

        if (!progress.HasRun)
        {
            return null;
        }

        var lastProgressAt = progress.LastAppliedAt ?? progress.StartedAt;
        var report = new BranchBoxChannelReport
        {
            Channel = Channel,
            CapabilityVersion = BranchBoxChannelCapability.Current,
            AppliedVersion = progress.PackageId?.ToString(),
            LastAttemptAt = lastProgressAt
        };

        switch (progress.Status)
        {
            case BootstrapRunStatus.Completed:
                report.LastSuccessAt = progress.CompletedAt ?? lastProgressAt;
                break;
            case BootstrapRunStatus.Failed:
                report.ConsecutiveFailureCount = 1;
                report.ErrorCode = progress.FailureCode
                    ?? BranchBoxChannelErrorCodes.SyncFailed(Channel);
                break;
            default:
                // Sürüyor: yaş "son ilerlemeden beri" ölçülür, iki uç da kutu saatinden.
                // Takılan aktarım bulutta böylece Stale'e döner.
                report.AgeSeconds = lastProgressAt.HasValue
                    ? Math.Max(0, (long)(_clock.Now - lastProgressAt.Value).TotalSeconds)
                    : null;
                break;
        }

        return report;
    }
}
