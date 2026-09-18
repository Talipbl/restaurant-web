using System.Globalization;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Restaurant.Devices.ChannelHealth;
using Restaurant.Shared.Data;
using Restaurant.Sync.Bootstrap;
using Restaurant.Sync.BranchCommands;
using Restaurant.Sync.Outbox;
using Restaurant.Sync.Runtime;
using Volo.Abp.MultiTenancy;
using Volo.Abp.Timing;
using Volo.Abp.Uow;

namespace Restaurant.BranchBox.Cloud;

/// <summary>
/// bkz. REST-330 - heartbeat'in TEK bir kanal raporunu üreten katkıcı.
///
/// <para>
/// Toplayıcıyı (<see cref="BranchBoxHeartbeatCollector"/>) her kanal için büyütmek yerine
/// kanal başına katkıcı: yeni kanal (ör. REST-331'in yazılım/sertifika hedefi) toplayıcıya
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
}

public sealed class CatalogChannelContributor : IBranchBoxHeartbeatChannelContributor
{
    private readonly ICatalogFreshnessProvider _provider;

    public CatalogChannelContributor(ICatalogFreshnessProvider provider) => _provider = provider;

    public BranchBoxChannel Channel => BranchBoxChannel.Catalog;

    public async Task<BranchBoxChannelReport?> CollectAsync(CancellationToken cancellationToken)
    {
        var freshness = await _provider.GetAsync();
        var isFailing = freshness.ConsecutiveFailureCount > 0;

        return new BranchBoxChannelReport
        {
            Channel = Channel,
            CapabilityVersion = BranchBoxChannelCapability.Current,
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

    public IdentityChannelContributor(IIdentityFreshnessProvider provider) => _provider = provider;

    public BranchBoxChannel Channel => BranchBoxChannel.Identity;

    public async Task<BranchBoxChannelReport?> CollectAsync(CancellationToken cancellationToken)
    {
        var freshness = await _provider.GetAsync();
        var isFailing = freshness.ConsecutiveFailureCount > 0;

        return new BranchBoxChannelReport
        {
            Channel = Channel,
            CapabilityVersion = BranchBoxChannelCapability.Current,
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

    public ConfigurationChannelContributor(IConfigurationFreshnessProvider provider) => _provider = provider;

    public BranchBoxChannel Channel => BranchBoxChannel.Configuration;

    public async Task<BranchBoxChannelReport?> CollectAsync(CancellationToken cancellationToken)
    {
        var freshness = await _provider.GetAsync();
        var isFailing = freshness.ConsecutiveFailureCount > 0;

        return new BranchBoxChannelReport
        {
            Channel = Channel,
            CapabilityVersion = BranchBoxChannelCapability.Current,
            AppliedVersion = freshness.AppliedHash,
            LastAttemptAt = freshness.LastAttemptAt,
            LastSuccessAt = freshness.LastSuccessAt,
            AgeSeconds = BranchBoxChannelCapability.ToSeconds(freshness.Age),
            ConsecutiveFailureCount = freshness.ConsecutiveFailureCount,
            ErrorCode = isFailing ? BranchBoxChannelErrorCodes.SyncFailed(Channel) : null,
            ErrorSummary = isFailing ? freshness.LastError : null
        };
    }
}

public sealed class DefinitionsChannelContributor : IBranchBoxHeartbeatChannelContributor
{
    private readonly IDefinitionFreshnessProvider _provider;

    public DefinitionsChannelContributor(IDefinitionFreshnessProvider provider) => _provider = provider;

    public BranchBoxChannel Channel => BranchBoxChannel.Definitions;

    public async Task<BranchBoxChannelReport?> CollectAsync(CancellationToken cancellationToken)
    {
        var freshness = await _provider.GetAsync();
        var isFailing = freshness.ConsecutiveFailureCount > 0;

        return new BranchBoxChannelReport
        {
            Channel = Channel,
            CapabilityVersion = BranchBoxChannelCapability.Current,
            AppliedVersion = freshness.AppliedHash,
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
/// Stok komutları İKİ yönlü tek kanal olarak raporlanır: kutudan buluta outbox (REST-298/299)
/// ve buluttan kutuya envanter komutu inbox'ı (REST-329). Operatörün sorusu "şubenin stok
/// hareketleri akıyor mu"dur; yönü ayrı ayrı sormak ekranı ikiye bölerdi. Kendiliğinden
/// düzelmeyen iş (outbox dead-letter + inbox elle müdahale) dead-letter olarak toplanır.
/// </summary>
public sealed class StockCommandsChannelContributor : IBranchBoxHeartbeatChannelContributor
{
    private readonly ISyncCommandMetricsProvider _outboxMetrics;
    private readonly IBranchCommandInboxMetricsProvider _inboxMetrics;

    public StockCommandsChannelContributor(
        ISyncCommandMetricsProvider outboxMetrics,
        IBranchCommandInboxMetricsProvider inboxMetrics)
    {
        _outboxMetrics = outboxMetrics;
        _inboxMetrics = inboxMetrics;
    }

    public BranchBoxChannel Channel => BranchBoxChannel.StockCommands;

    public async Task<BranchBoxChannelReport?> CollectAsync(CancellationToken cancellationToken)
    {
        var outbox = await _outboxMetrics.GetAsync(cancellationToken);
        var inbox = await _inboxMetrics.GetAsync(cancellationToken);

        var errorCode = inbox.LastErrorCode
            ?? (outbox.LastError != null ? BranchBoxChannelErrorCodes.SyncFailed(Channel) : null);

        return new BranchBoxChannelReport
        {
            Channel = Channel,
            CapabilityVersion = BranchBoxChannelCapability.Current,
            LastSuccessAt = Max(outbox.LastSuccessAt, inbox.LastCompletedAt),
            PendingCount = outbox.PendingCount + inbox.PendingCount,
            OldestPendingAgeSeconds = Max(outbox.OldestPendingAgeSeconds, inbox.OldestPendingAgeSeconds),
            DeadLetterCount = outbox.DeadLetteredCount + inbox.ManualInterventionCount,
            ErrorCode = errorCode,
            ErrorSummary = outbox.LastError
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

/// <summary>
/// REST-331 öncesi yazılım rollout'u ve sertifika rotasyonu: kanal TANINIR ama kutu henüz olgu
/// üretemez (hedef durumu sözleşmesi yok). Yetenek sürümü 0 bildirilir; bulut bunu
/// <c>Unknown</c> gösterir. REST-331'de bu sınıf gerçek katkıcıyla değiştirilir, sözleşme aynı kalır.
/// </summary>
public sealed class PendingCapabilityChannelContributor : IBranchBoxHeartbeatChannelContributor
{
    public PendingCapabilityChannelContributor(BranchBoxChannel channel) => Channel = channel;

    public BranchBoxChannel Channel { get; }

    public Task<BranchBoxChannelReport?> CollectAsync(CancellationToken cancellationToken) =>
        Task.FromResult<BranchBoxChannelReport?>(new BranchBoxChannelReport
        {
            Channel = Channel,
            CapabilityVersion = 0
        });
}
