using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using System;
using System.Threading;
using System.Threading.Tasks;

namespace Restaurant.Sync.Outbox;

public class SyncCommandWorker : BackgroundService
{
    private readonly SyncCommandDispatchService _dispatchService;
    private readonly SyncCommandOptions _options;

    public ILogger<SyncCommandWorker> Logger { get; set; } = NullLogger<SyncCommandWorker>.Instance;

    public SyncCommandWorker(
        SyncCommandDispatchService dispatchService,
        IOptions<SyncCommandOptions> options)
    {
        _dispatchService = dispatchService;
        _options = options.Value;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!_options.IsConfigured)
        {
            Logger.LogInformation("Komut senkronu kapalı veya yapılandırılmamış.");
            return;
        }

        var failureDelay = _options.BaseRetryDelay;
        while (!stoppingToken.IsCancellationRequested)
        {
            TimeSpan delay;
            try
            {
                var result = await _dispatchService.RunOnceAsync(stoppingToken);
                if (result.IsBlocked)
                {
                    Logger.LogError("Komut kuyruğu dead-letter kaydı nedeniyle bloklandı: {Error}", result.Error);
                    // Bloklu kuyruğu yoklamak yalnız yerel bir sorgudur; uzun bekleme, dead-letter
                    // yeniden kuyruğa alındıktan sonra satışların 15 dakika bulutta görünmemesi demekti.
                    delay = _options.BaseRetryDelay;
                }
                else if (result.IsSuccess)
                {
                    failureDelay = _options.BaseRetryDelay;
                    delay = result.HasMore ? TimeSpan.Zero : _options.PollInterval;
                }
                else
                {
                    delay = failureDelay;
                    failureDelay = Min(failureDelay + failureDelay, _options.MaxRetryDelay);
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception exception)
            {
                Logger.LogError(exception, "Komut senkron döngüsü beklenmedik biçimde hata verdi.");
                delay = failureDelay;
                failureDelay = Min(failureDelay + failureDelay, _options.MaxRetryDelay);
            }

            if (delay > TimeSpan.Zero)
            {
                await Task.Delay(delay, stoppingToken);
            }
        }
    }

    private static TimeSpan Min(TimeSpan left, TimeSpan right) => left < right ? left : right;
}
