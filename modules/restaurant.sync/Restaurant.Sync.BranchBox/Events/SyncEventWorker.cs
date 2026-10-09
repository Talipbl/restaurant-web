using System;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace Restaurant.Sync.Events;

/// <summary>Olay outbox'ını düzenli aralıkla boşaltır. Hat kapalıyken hiç dönmez.</summary>
public class SyncEventWorker : BackgroundService
{
    private readonly SyncEventDispatchService _dispatchService;
    private readonly SyncEventSyncOptions _options;

    public ILogger<SyncEventWorker> Logger { get; set; } = NullLogger<SyncEventWorker>.Instance;

    public SyncEventWorker(SyncEventDispatchService dispatchService, IOptions<SyncEventSyncOptions> options)
    {
        _dispatchService = dispatchService;
        _options = options.Value;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!_options.Enabled)
        {
            Logger.LogInformation("Olay hattı kapalı.");
            return;
        }

        while (!stoppingToken.IsCancellationRequested)
        {
            // Her akışın kendi bekleme süresi outbox'ta tutulur; worker yalnız yoklar. Beklenmeyen
            // hata kutu sürecini durdurmamalı: döngü bir sonraki turda yeniden dener.
            try
            {
                await _dispatchService.RunOnceAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception exception)
            {
                Logger.LogError(exception, "Olay gönderim döngüsü beklenmedik biçimde hata verdi.");
            }

            await Task.Delay(_options.PollInterval, stoppingToken);
        }
    }
}
