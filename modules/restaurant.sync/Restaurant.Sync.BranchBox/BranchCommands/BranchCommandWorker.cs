using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using System;
using System.Threading;
using System.Threading.Tasks;

namespace Restaurant.Sync.BranchCommands;

public class BranchCommandWorker : BackgroundService
{
    private readonly BranchCommandExecutionService _service;
    private readonly BranchCommandOptions _options;
    private readonly ILogger<BranchCommandWorker> _logger;

    public BranchCommandWorker(BranchCommandExecutionService service,
        IOptions<BranchCommandOptions> options, ILogger<BranchCommandWorker> logger)
    {
        _service = service;
        _options = options.Value;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!_options.IsConfigured)
            return;
        var retry = _options.BaseRetryDelay;
        while (!stoppingToken.IsCancellationRequested)
        {
            var result = await _service.RunOnceAsync(stoppingToken);
            if (result.IsRevoked)
                return;
            var delay = result.IsSuccess ? _options.PollInterval : retry;
            retry = result.IsSuccess ? _options.BaseRetryDelay
                : TimeSpan.FromTicks(Math.Min(retry.Ticks * 2, _options.MaxRetryDelay.Ticks));
            if (!result.IsSuccess && !result.IsIdle)
                _logger.LogWarning("Branch komut döngüsü başarısız: {Error}", result.Error);
            try { await Task.Delay(delay, stoppingToken); }
            catch (OperationCanceledException) { return; }
        }
    }
}
