using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using System;
using System.Threading;
using System.Threading.Tasks;

namespace Restaurant.Sync.Runtime;

public class DefinitionSyncWorker : BackgroundService
{
    private readonly DefinitionSyncService _service;
    private readonly DefinitionSyncOptions _options;
    private readonly ILogger<DefinitionSyncWorker> _logger;

    public DefinitionSyncWorker(
        DefinitionSyncService service,
        IOptions<DefinitionSyncOptions> options,
        ILogger<DefinitionSyncWorker> logger)
    {
        _service = service;
        _options = options.Value;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!_options.IsConfigured)
        {
            return;
        }

        var retry = _options.BaseRetryDelay;
        while (!stoppingToken.IsCancellationRequested)
        {
            DefinitionSyncResult result;
            try
            {
                result = await _service.RunOnceAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                // Döngü ölmemeli: servis HTTP zaman aşımını (TaskCanceledException) yakalamıyor;
                // buradan kaçarsa StopHost kutunun tamamını durdurur.
                _logger.LogError(ex, "Reçete/tanım senkron döngüsü beklenmedik biçimde hata verdi.");
                result = DefinitionSyncResult.Failed(ex.Message);
            }

            if (result.IsRevoked)
            {
                _logger.LogError("Kutu iptal edildi; reçete/tanım senkronu durduruldu.");
                return;
            }

            var delay = !result.IsConfigured
                ? _options.ProvisioningPollInterval
                : result.IsProtocolMismatch
                    ? _options.DisabledPollInterval
                : result.IsDisabled
                    ? _options.DisabledPollInterval
                    : result.IsSuccess ? _options.Interval : retry;

            if (result.IsProtocolMismatch)
            {
                _logger.LogError(
                    "Reçete/tanım kanalı sözleşme uyuşmazlığı nedeniyle çalışmıyor: {Error}",
                    result.Error);
            }

            retry = result.IsSuccess || result.IsDisabled || result.IsProtocolMismatch
                ? _options.BaseRetryDelay
                : TimeSpan.FromTicks(Math.Min(retry.Ticks * 2, _options.MaxRetryDelay.Ticks));

            try
            {
                await Task.Delay(delay, stoppingToken);
            }
            catch (OperationCanceledException)
            {
                break;
            }
        }
    }
}
