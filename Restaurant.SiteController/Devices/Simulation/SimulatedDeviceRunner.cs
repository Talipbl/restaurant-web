using System;
using System.Threading;
using System.Threading.Tasks;

namespace Restaurant.SiteController.Devices.Simulation
{
    /// <summary>
    /// Simülatör adaptörlerinin ortak davranış motoru. Üç adaptörün de aynı arıza senaryolarını
    /// aynı şekilde üretmesi için tek yerde toplanmıştır — yoksa "timeout" yazıcıda başka,
    /// ödemede başka anlama gelir ve testler birbirini yanıltır.
    ///
    /// Saat dışarıdan verilir (<see cref="Func{DateTime}"/>): testin zamanı kontrol edebilmesi
    /// gerekir, ve kutuda zaman damgasını kimin vurduğu başlı başına bir karardır (bkz. ADR.md).
    /// </summary>
    public class SimulatedDeviceRunner
    {
        private readonly SimulatedDeviceOptions _options;
        private readonly Func<DateTime> _clock;

        public SimulatedDeviceRunner(SimulatedDeviceOptions options, Func<DateTime>? clock = null)
        {
            _options = options;
            _clock = clock ?? (() => DateTime.UtcNow);
        }

        public SimulatedDeviceOptions Options => _options;

        public DeviceHealth Probe()
        {
            var now = _clock();

            if (!_options.IsReachable)
            {
                return DeviceHealth.Unreachable(now, "Simülatör: cihaza ulaşılamıyor.");
            }

            return _options.IsReady
                ? DeviceHealth.Ready(now)
                : DeviceHealth.NotReady(now, "Simülatör: cihaz hazır değil.");
        }

        /// <summary>
        /// Yapılandırılan senaryoyu üretir. İptal (cancellation) BASTIRILMAZ: çağıran iptal
        /// ettiyse <see cref="OperationCanceledException"/> yukarı çıkar. Bunu sessizce bir
        /// sonuca çevirmek, üst katmanın "komut gönderildi mi" sorusunu cevapsız bırakırdı.
        /// </summary>
        public async Task<DeviceCommandResult> RunAsync(CancellationToken cancellationToken)
        {
            if (_options.Latency > TimeSpan.Zero)
            {
                await Task.Delay(_options.Latency, cancellationToken);
            }

            cancellationToken.ThrowIfCancellationRequested();

            var now = _clock();

            return _options.Behavior switch
            {
                SimulatedBehavior.Success => DeviceCommandResult.Success(now),

                SimulatedBehavior.Failure => DeviceCommandResult.Failure(
                    _options.FailureCode, now, "Simülatör: kesin başarısızlık."),

                SimulatedBehavior.Timeout => DeviceCommandResult.Timeout(
                    now, "Simülatör: cihaz süresi içinde cevap vermedi."),

                // Üst katmana TimedOut döner - "geç başarı"nın bütün mesele olduğu yer burası:
                // çağıran taraf için sonuç belirsizdir, cihazda ise işlem tamamlanmıştır.
                SimulatedBehavior.LateSuccess => DeviceCommandResult.Timeout(
                    now, "Simülatör: cihaz geç cevap verdi; işlem cihazda TAMAMLANDI."),

                SimulatedBehavior.ConnectionLost => DeviceCommandResult.Unknown(
                    now, "Simülatör: bağlantı koptu, cevap kayboldu."),

                _ => DeviceCommandResult.Failure("Device:UnknownBehavior", now)
            };
        }

        /// <summary>
        /// <see cref="SimulatedBehavior.LateSuccess"/> senaryosunda cihazın gerçekte ne olduğunu
        /// söyler. Gerçek hayatta bunun karşılığı sağlayıcı durum sorgusudur; testte, üst katmanın
        /// timeout'tan sonra sorgulayıp doğru sonuca varıp varmadığını doğrulamaya yarar.
        /// </summary>
        public DeviceCommandResult RevealActualOutcome()
        {
            var now = _clock();

            return _options.Behavior switch
            {
                SimulatedBehavior.LateSuccess => DeviceCommandResult.Success(now),
                SimulatedBehavior.Timeout => DeviceCommandResult.Failure(_options.FailureCode, now),
                SimulatedBehavior.ConnectionLost => DeviceCommandResult.Unknown(now),
                _ => DeviceCommandResult.Success(now)
            };
        }
    }
}
