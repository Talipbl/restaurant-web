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
    /// bkz. REST-297 - kimlik senkronunu periyodik koşturan döngü.
    ///
    /// Provizyonlanmamış kutuda döngü SONLANMAZ, bekler: enrollment aynı süreçte tamamlandığında
    /// kanalın kendiliğinden devreye girmesi gerekir (katalog kanalında bir kez bu tuzağa
    /// düşüldü). Yalnız bulut adresi hiç verilmemişse başlamaz — o bir yapılandırma eksiğidir ve
    /// çalışırken düzelmez.
    /// </summary>
    public class IdentitySyncWorker : BackgroundService
    {
        private readonly IdentitySyncService _syncService;
        private readonly IdentitySyncOptions _options;

        public ILogger<IdentitySyncWorker> Logger { get; set; }

        public IdentitySyncWorker(
            IdentitySyncService syncService,
            IOptions<IdentitySyncOptions> options)
        {
            _syncService = syncService;
            _options = options.Value;

            Logger = NullLogger<IdentitySyncWorker>.Instance;
        }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            if (!_options.IsConfigured)
            {
                // Sessizce beklemek yerine SÖYLENİR: kullanıcıların kutuya hiç inmemesinin en sık
                // sebebi eksik yapılandırmadır ve loglanmazsa "giriş yapamıyorum" olarak döner.
                Logger.LogWarning("Kimlik senkronu yapılandırılmadığı için başlatılmadı (CloudBaseUrl).");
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
                                "Kimlik senkronu: {Count} kayıt, {Pages} sayfa.",
                                result.AppliedRecordCount, result.PageCount);
                        }
                    }
                    else if (result.IsRevoked)
                    {
                        // İptal edilmiş kutu için tekrar denemenin anlamı yok; durum operatöre
                        // görünür ve döngü durur.
                        Logger.LogError("Kutunun kimliği iptal edilmiş; kimlik senkronu durduruldu.");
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
                    // Döngü ölmemeli: sessizce duran bir kimlik senkronu, iptal edilmiş bir
                    // kullanıcının şubede süresiz giriş yapabilmesi demektir.
                    Logger.LogError(ex, "Kimlik senkron döngüsü beklenmedik biçimde hata verdi.");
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
