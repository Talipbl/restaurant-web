using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using System;
using System.Threading;
using System.Threading.Tasks;

namespace Restaurant.Sync.Runtime
{
    /// <summary>
    /// bkz. REST-326 - yapılandırma senkronunu periyodik koşturan döngü.
    ///
    /// <para>
    /// <see cref="CatalogSyncWorker"/> ile aynı desen; tek farkı "kanal kapalı" durumunun ayrı
    /// bir bekleme süresi olması. Kapalı kanalı normal aralıkla yoklamak boşuna trafik, hata
    /// gibi ele almak ise yanıltıcı olurdu — bayrak varsayılan kapalı geldiği için her kutu
    /// açılışta "arızalı" görünürdü.
    /// </para>
    /// </summary>
    public class ConfigurationSyncWorker : BackgroundService
    {
        private readonly ConfigurationSyncService _syncService;
        private readonly ConfigurationSyncOptions _options;

        public ILogger<ConfigurationSyncWorker> Logger { get; set; }

        public ConfigurationSyncWorker(
            ConfigurationSyncService syncService,
            IOptions<ConfigurationSyncOptions> options)
        {
            _syncService = syncService;
            _options = options.Value;

            Logger = NullLogger<ConfigurationSyncWorker>.Instance;
        }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            if (!_options.IsConfigured)
            {
                Logger.LogWarning(
                    "Yapılandırma senkronu yapılandırılmadığı için başlatılmadı (CloudBaseUrl).");
                return;
            }

            var failureDelay = _options.BaseRetryDelay;

            while (!stoppingToken.IsCancellationRequested)
            {
                TimeSpan delay;

                try
                {
                    var result = await _syncService.RunOnceAsync(stoppingToken);

                    if (!result.IsConfigured)
                    {
                        delay = _options.ProvisioningPollInterval;
                    }
                    else if (result.IsRevoked)
                    {
                        Logger.LogError(
                            "Kutunun kimliği iptal edilmiş; yapılandırma senkronu durduruldu.");
                        return;
                    }
                    else if (result.IsProtocolMismatch)
                    {
                        // Sözleşme uyuşmazlığı yeniden denemeyle ÇÖZÜLMEZ; çözümü kutunun
                        // güncellenmesidir. Döngüyü durdurmuyoruz çünkü güncelleme geldiğinde
                        // kanal kendiliğinden iyileşmeli; ama uzun aralıkla yokluyoruz.
                        Logger.LogError(
                            "Yapılandırma kanalı sözleşme uyuşmazlığı nedeniyle çalışmıyor: {Error}",
                            result.Error);

                        delay = _options.DisabledPollInterval;
                    }
                    else if (result.IsDisabled)
                    {
                        failureDelay = _options.BaseRetryDelay;
                        delay = _options.DisabledPollInterval;
                    }
                    else if (result.IsSuccess)
                    {
                        failureDelay = _options.BaseRetryDelay;
                        delay = _options.Interval;

                        if (result.AppliedRecordCount > 0)
                        {
                            Logger.LogInformation(
                                "Yapılandırma senkronu: {Count} satır uygulandı.",
                                result.AppliedRecordCount);
                        }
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
                catch (Exception ex)
                {
                    // Döngü ölmemeli: sessizce duran bir senkron, kutunun eski kuralla satmaya
                    // devam etmesi demektir ve bu fark edilmez.
                    Logger.LogError(ex, "Yapılandırma senkron döngüsü beklenmedik biçimde hata verdi.");
                    delay = failureDelay;
                    failureDelay = Min(failureDelay + failureDelay, _options.MaxRetryDelay);
                }

                await DelayAsync(delay, stoppingToken);
            }
        }

        private static async Task DelayAsync(TimeSpan delay, CancellationToken cancellationToken)
        {
            try
            {
                await Task.Delay(delay, cancellationToken);
            }
            catch (OperationCanceledException)
            {
            }
        }

        private static TimeSpan Min(TimeSpan left, TimeSpan right) => left < right ? left : right;
    }
}
