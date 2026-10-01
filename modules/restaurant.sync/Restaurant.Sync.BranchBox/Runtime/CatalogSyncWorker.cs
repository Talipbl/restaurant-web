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
    /// bkz. REST-296 - katalog senkronunu periyodik koşturan döngü.
    ///
    /// Döngünün tek işi zamanlama: bir turun nasıl yürüdüğü <see cref="CatalogSyncService"/>'in
    /// işidir. Başarısızlıkta bekleme üstel olarak büyür - internet kesikken bulutu her beş
    /// dakikada bir denemek ne kutuya ne buluta bir şey kazandırır, ama bağlantı geri geldiğinde
    /// de saatlerce beklenmemelidir; bu yüzden tavan sınırlıdır.
    /// </summary>
    public class CatalogSyncWorker : BackgroundService
    {
        private readonly CatalogSyncService _syncService;
        private readonly CatalogSyncOptions _options;

        public ILogger<CatalogSyncWorker> Logger { get; set; }

        public CatalogSyncWorker(
            CatalogSyncService syncService,
            IOptions<CatalogSyncOptions> options)
        {
            _syncService = syncService;
            _options = options.Value;

            Logger = NullLogger<CatalogSyncWorker>.Instance;
        }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            if (!_options.IsConfigured)
            {
                // Provizyonlanmamış kutu sessizce beklemez, bunu SÖYLER: "katalog hiç gelmiyor"
                // sorununun en sık sebebi eksik yapılandırmadır ve loglanmazsa fark edilmez.
                Logger.LogWarning(
                    "Katalog senkronu yapılandırılmadığı için başlatılmadı (CloudBaseUrl).");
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
                    else if (result.IsSuccess)
                    {
                        failureDelay = _options.BaseRetryDelay;
                        delay = _options.Interval;

                        if (result.AppliedRecordCount > 0)
                        {
                            Logger.LogInformation(
                                "Katalog senkronu: {Count} kayıt, {Pages} sayfa.",
                                result.AppliedRecordCount, result.PageCount);
                        }
                    }
                    else if (result.IsRevoked)
                    {
                        // İptal edilmiş kutu için tekrar denemenin anlamı yok; durum operatöre
                        // görünür ve döngü durur.
                        Logger.LogError("Kutunun kimliği iptal edilmiş; katalog senkronu durduruldu.");
                        return;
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
                    // Döngü ölmemeli: sessizce duran bir senkron, kutunun eski fiyatla satmaya
                    // devam etmesi demektir ve bu fark edilmez.
                    Logger.LogError(ex, "Katalog senkron döngüsü beklenmedik biçimde hata verdi.");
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
