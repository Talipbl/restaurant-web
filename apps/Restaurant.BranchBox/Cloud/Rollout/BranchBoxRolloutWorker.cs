using Microsoft.Extensions.Options;

namespace Restaurant.BranchBox.Cloud.Rollout;

/// <summary>
/// bkz. REST-331 Faz 2 - yazılım hedefini periyodik çeker. Heartbeat'ten AYRI döngüdür: paket
/// indirmesi dakikalar sürebilir ve heartbeat'i bekletmemeli (kutu bulutta çevrimdışı görünürdü).
/// </summary>
public sealed class BranchBoxRolloutWorker : BackgroundService
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly BranchBoxCloudAgentOptions _cloudOptions;
    private readonly BranchBoxRolloutOptions _options;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<BranchBoxRolloutWorker> _logger;

    public BranchBoxRolloutWorker(
        IServiceScopeFactory scopeFactory,
        IOptions<BranchBoxCloudAgentOptions> cloudOptions,
        IOptions<BranchBoxRolloutOptions> options,
        TimeProvider timeProvider,
        ILogger<BranchBoxRolloutWorker> logger)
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
            BranchBoxRolloutRunStatus status;
            try
            {
                using var scope = _scopeFactory.CreateScope();
                status = await scope.ServiceProvider.GetRequiredService<BranchBoxRolloutService>()
                    .RunOnceAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception exception)
            {
                // Tur hatası döngüyü düşürmez: rollout, satışın yanında çalışan ikincil bir iştir.
                _logger.LogError(exception, "Yazılım güncelleme turu başarısız oldu.");
                status = BranchBoxRolloutRunStatus.Failed;
            }

            if (status == BranchBoxRolloutRunStatus.Revoked)
            {
                _logger.LogError("BranchBox kimliği iptal edilmiş; yazılım güncelleme döngüsü durduruldu.");
                return;
            }

            var delay = status is BranchBoxRolloutRunStatus.Pending or BranchBoxRolloutRunStatus.Failed
                ? _options.PollInterval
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
