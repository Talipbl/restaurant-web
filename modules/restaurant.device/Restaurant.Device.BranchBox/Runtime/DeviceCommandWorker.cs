using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using System;
using System.Threading;
using System.Threading.Tasks;

namespace Restaurant.Devices.Runtime
{
    /// <summary>
    /// bkz. REST-310 - kuyruğu sürekli boşaltan döngü. Kutuda TEK örnek koşar: cihazlar paralel
    /// sürülebilir şeyler değildir (aynı yazıcıya iki iş aynı anda gönderilemez) ve tek worker,
    /// kira sahipliğini de basit tutar.
    ///
    /// Döngünün kendisi yalnızca üç şey yapar: açılışta toparlama, sıradaki işi işleme, boşsa
    /// bekleme. İşin nasıl çalıştırıldığı <see cref="DeviceCommandProcessor"/>'ın işidir.
    /// </summary>
    public class DeviceCommandWorker : BackgroundService
    {
        private readonly DeviceCommandProcessor _processor;
        private readonly DeviceWorkerOptions _options;

        public ILogger<DeviceCommandWorker> Logger { get; set; }

        public DeviceCommandWorker(
            DeviceCommandProcessor processor,
            IOptions<DeviceWorkerOptions> options)
        {
            _processor = processor;
            _options = options.Value;

            Logger = NullLogger<DeviceCommandWorker>.Instance;
        }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            await ReclaimOrphanedAsync();

            var idleDelay = _options.MinIdleDelay;

            while (!stoppingToken.IsCancellationRequested)
            {
                bool processed;

                try
                {
                    processed = await _processor.ProcessNextAsync(stoppingToken);
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                {
                    break;
                }
                catch (Exception ex)
                {
                    // Döngü ölmemeli. Veritabanı bir an erişilemez olduğunda worker'ın sessizce
                    // durması, kutuyu "çalışıyor ama hiçbir fiş basmıyor" hâline sokardı — bu,
                    // çökmüş olmaktan daha kötüdür çünkü fark edilmez.
                    Logger.LogError(ex, "Cihaz komut döngüsü hata verdi; beklenip devam edilecek.");
                    processed = false;
                }

                if (processed)
                {
                    // İş çıktıysa hemen sıradakine bak: yoğun serviste fişler arka arkaya gelir.
                    idleDelay = _options.MinIdleDelay;
                    continue;
                }

                await DelayAsync(idleDelay, stoppingToken);

                // Boş kaldıkça bekleme iki katına çıkar. Sabit kısa bekleme, gece boyunca boş duran
                // kutunun veritabanını saniyede beş kez dövmesi demek olurdu.
                idleDelay = Min(idleDelay + idleDelay, _options.MaxIdleDelay);
            }
        }

        private async Task ReclaimOrphanedAsync()
        {
            try
            {
                var reclaimed = await _processor.ReclaimOrphanedAsync();

                if (reclaimed > 0)
                {
                    Logger.LogWarning(
                        "Önceki kutu sürecinden kalan {Count} cihaz komutu kuyruğa geri alındı.", reclaimed);
                }
            }
            catch (Exception ex)
            {
                // Toparlama yapılamazsa işler kiraları düşene kadar bekler; döngü yine de başlamalı.
                Logger.LogError(ex, "Yarım kalmış cihaz komutları toparlanamadı.");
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
