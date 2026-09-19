using Microsoft.Extensions.Options;
using Restaurant.BranchBox.Cloud;
using Restaurant.Devices.ChannelHealth;

namespace Restaurant.BranchBox.Security.Certificates;

/// <summary>
/// bkz. REST-331 Faz 4 - LAN sertifikası turunu periyodik çalıştırır. Heartbeat ve rollout'tan
/// ayrı döngüdür: TLS el sıkışma sınaması ve anahtar üretimi onları bekletmemeli.
/// </summary>
public sealed class BranchBoxLanCertificateWorker : BackgroundService
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly BranchBoxCloudAgentOptions _cloudOptions;
    private readonly BranchBoxLanCertificateOptions _options;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<BranchBoxLanCertificateWorker> _logger;

    public BranchBoxLanCertificateWorker(
        IServiceScopeFactory scopeFactory,
        IOptions<BranchBoxCloudAgentOptions> cloudOptions,
        IOptions<BranchBoxLanCertificateOptions> options,
        TimeProvider timeProvider,
        ILogger<BranchBoxLanCertificateWorker> logger)
    {
        _scopeFactory = scopeFactory;
        _cloudOptions = cloudOptions.Value;
        _options = options.Value;
        _timeProvider = timeProvider;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!_cloudOptions.IsConfigured)
        {
            return;
        }

        while (!stoppingToken.IsCancellationRequested)
        {
            BranchBoxLanCertificateRunStatus status;
            try
            {
                using var scope = _scopeFactory.CreateScope();
                status = await scope.ServiceProvider.GetRequiredService<BranchBoxLanCertificateService>()
                    .RunOnceAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception exception)
            {
                // Tur hatası döngüyü düşürmez: kutu elindeki sertifikayla sunmaya devam eder.
                _logger.LogError(exception, "LAN sertifikası turu başarısız oldu.");
                status = BranchBoxLanCertificateRunStatus.Failed;
            }

            if (status == BranchBoxLanCertificateRunStatus.Revoked)
            {
                _logger.LogError("BranchBox kimliği iptal edilmiş; LAN sertifikası döngüsü durduruldu.");
                return;
            }

            var delay = status is BranchBoxLanCertificateRunStatus.Pending or BranchBoxLanCertificateRunStatus.Failed
                ? _options.PendingPollInterval
                : _options.IdlePollInterval;

            try
            {
                await Task.Delay(delay, _timeProvider, stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
        }
    }
}

/// <summary>
/// bkz. REST-330 / REST-331 Faz 4 - heartbeat'in sertifika kanalı. REST-330'daki yetenek sürümü 0
/// katkıcısının yerini alır.
///
/// <para>
/// Uygulanan sürüm SUNULAN sertifikanın parmak izidir (yönetilen ya da elle kurulmuş); bulut
/// hedefi verdiği son sertifikanın parmak izi olarak bilir, ikisi ayrışırsa kanal gecikir.
/// </para>
/// </summary>
public sealed class CertificateRotationChannelContributor : IBranchBoxHeartbeatChannelContributor
{
    private readonly BranchBoxLanCertificateStore _store;
    private readonly BranchBoxCertificateProvider _provider;
    private readonly TimeProvider _timeProvider;

    public CertificateRotationChannelContributor(
        BranchBoxLanCertificateStore store,
        BranchBoxCertificateProvider provider,
        TimeProvider timeProvider)
    {
        _store = store;
        _provider = provider;
        _timeProvider = timeProvider;
    }

    public BranchBoxChannel Channel => BranchBoxChannel.CertificateRotation;

    public async Task<BranchBoxChannelReport?> CollectAsync(CancellationToken cancellationToken)
    {
        var state = await _store.ReadStateAsync(cancellationToken);

        // Hiç çalışmamış döngü "bilgi yok"tur (bulut ajanı kapalı kurulum).
        if (state.LastAttemptAt == null)
        {
            return null;
        }

        var now = _timeProvider.GetUtcNow().UtcDateTime;
        var served = _provider.SelectCertificate();

        return new BranchBoxChannelReport
        {
            Channel = Channel,
            CapabilityVersion = 1,
            AppliedVersion = served?.Thumbprint,
            LastAttemptAt = state.LastAttemptAt,
            LastSuccessAt = state.LastSuccessAt,
            AgeSeconds = state.LastSuccessAt is { } success ? Math.Max(0, (long)(now - success).TotalSeconds) : null,
            PendingCount = state.PendingPublicKeySha256 != null ? 1 : 0,
            ErrorCode = state.ErrorCode
        };
    }
}
