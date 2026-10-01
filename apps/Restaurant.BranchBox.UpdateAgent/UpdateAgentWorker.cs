namespace Restaurant.BranchBox.UpdateAgent;

/// <summary>bkz. REST-331 Faz 3 - agent turunu periyodik çalıştırır. Tur hatası döngüyü düşürmez.</summary>
public sealed class UpdateAgentWorker : BackgroundService
{
    private readonly UpdateAgentProcessor _processor;
    private readonly UpdateAgentOptions _options;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<UpdateAgentWorker> _logger;

    public UpdateAgentWorker(
        UpdateAgentProcessor processor,
        UpdateAgentOptions options,
        TimeProvider timeProvider,
        ILogger<UpdateAgentWorker> logger)
    {
        _processor = processor;
        _options = options;
        _timeProvider = timeProvider;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                var result = await _processor.RunOnceAsync(stoppingToken);
                if (result is not (UpdateAgentRunResult.Idle or UpdateAgentRunResult.AlreadyHandled
                    or UpdateAgentRunResult.OutsideWindow))
                {
                    _logger.LogInformation("Güncelleme turu: {Result}", result);
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception exception)
            {
                _logger.LogError(exception, "Güncelleme turu başarısız oldu.");
            }

            try
            {
                await Task.Delay(_options.PollInterval, _timeProvider, stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
        }
    }
}
