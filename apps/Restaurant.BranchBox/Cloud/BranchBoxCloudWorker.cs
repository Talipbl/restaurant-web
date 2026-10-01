using Microsoft.Extensions.Options;

namespace Restaurant.BranchBox.Cloud;

public sealed class BranchBoxCloudWorker : BackgroundService
{
    private readonly BranchBoxCloudAgent _agent;
    private readonly BranchBoxCloudAgentOptions _options;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<BranchBoxCloudWorker> _logger;

    public BranchBoxCloudWorker(
        BranchBoxCloudAgent agent,
        IOptions<BranchBoxCloudAgentOptions> options,
        TimeProvider timeProvider,
        ILogger<BranchBoxCloudWorker> logger)
    {
        _agent = agent;
        _options = options.Value;
        _timeProvider = timeProvider;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!_options.IsConfigured)
        {
            _logger.LogInformation("BranchBox bulut ajanı kapalı veya yapılandırılmamış.");
            return;
        }

        var failureDelay = _options.BaseRetryDelay;
        while (!stoppingToken.IsCancellationRequested)
        {
            BranchBoxCloudRunResult result;
            try
            {
                result = await _agent.RunOnceAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }

            TimeSpan delay;

            switch (result.Status)
            {
                case BranchBoxCloudRunStatus.Success:
                    failureDelay = _options.BaseRetryDelay;
                    delay = _options.HeartbeatInterval;
                    break;
                case BranchBoxCloudRunStatus.NotProvisioned:
                    delay = _options.BaseRetryDelay;
                    break;
                case BranchBoxCloudRunStatus.Revoked:
                    _logger.LogError("BranchBox kimliği iptal edilmiş; bulut ajanı durduruldu.");
                    return;
                case BranchBoxCloudRunStatus.ReprovisionRequired:
                    _logger.LogError("BranchBox yeniden provizyon gerektiriyor; bulut ajanı durduruldu.");
                    return;
                case BranchBoxCloudRunStatus.Rejected:
                    _logger.LogError("Bulut BranchBox kimliğini kabul etmedi; otomatik enrollment yapılmayacak.");
                    delay = _options.MaxRetryDelay;
                    break;
                default:
                    _logger.LogWarning("BranchBox bulut turu başarısız: {Error}", result.Error);
                    delay = BranchBoxCloudRetryPolicy.AddJitter(failureDelay, Random.Shared.NextDouble());
                    failureDelay = BranchBoxCloudRetryPolicy.NextDelay(failureDelay, _options.MaxRetryDelay);
                    break;
            }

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

public static class BranchBoxCloudRetryPolicy
{
    public static TimeSpan AddJitter(TimeSpan delay, double sample)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(sample, 0);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(sample, 1);

        var factor = 0.8 + (sample * 0.4);
        return TimeSpan.FromMilliseconds(Math.Max(1, delay.TotalMilliseconds * factor));
    }

    public static TimeSpan NextDelay(TimeSpan current, TimeSpan maximum)
    {
        if (current >= maximum || current > TimeSpan.MaxValue - current)
        {
            return maximum;
        }

        var doubled = current + current;
        return doubled < maximum ? doubled : maximum;
    }
}
