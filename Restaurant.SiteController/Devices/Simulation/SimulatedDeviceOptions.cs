using System;

namespace Restaurant.SiteController.Devices.Simulation
{
    /// <summary>
    /// Simülatör adaptörlerinin davranışını belirler. Donanım gelmeden geliştirme yapabilmenin
    /// yanı sıra asıl amacı ARIZA senaryolarını üretebilmektir: gerçek cihazla "kâğıt bitti",
    /// "fiş çıktı ama cevap kayboldu" veya "cihaz geç cevap verdi" durumlarını istediğin anda
    /// üretemezsin, ama sistemin bu durumlarda ne yaptığı tam da doğrulanması gereken şeydir.
    /// </summary>
    public class SimulatedDeviceOptions
    {
        public const string SectionName = "SiteController:DeviceSimulator";

        public SimulatedBehavior Behavior { get; set; } = SimulatedBehavior.Success;

        /// <summary>Cihazın cevap verme süresi; gerçekçi gecikmeyi ve timeout'u taklit eder.</summary>
        public TimeSpan Latency { get; set; } = TimeSpan.Zero;

        /// <summary>
        /// <see cref="SimulatedBehavior.LateSuccess"/> senaryosunda cihazın "geç" cevabı.
        /// Üst katman o ana kadar TimedOut görmüştür; işlem gerçekte BAŞARILI olmuştur.
        /// Ödeme tarafında bu, mutabakat kuyruğunun neden gerekli olduğunu gösteren senaryodur.
        /// </summary>
        public TimeSpan LateResponseDelay { get; set; } = TimeSpan.FromSeconds(5);

        public string FailureCode { get; set; } = "Device:Simulated";

        public bool IsReachable { get; set; } = true;

        public bool IsReady { get; set; } = true;
    }

    public enum SimulatedBehavior
    {
        /// <summary>Komut başarıyla tamamlanır.</summary>
        Success = 1,

        /// <summary>Komut kesin olarak başarısız olur (kâğıt yok, kapak açık). Güvenle tekrarlanabilir.</summary>
        Failure = 2,

        /// <summary>Cihaz süresi içinde cevap vermez. Komutun çalışıp çalışmadığı bilinmez.</summary>
        Timeout = 3,

        /// <summary>Cihaz geç cevap verir: üst katman timeout görür, işlem aslında başarılıdır.</summary>
        LateSuccess = 4,

        /// <summary>Bağlantı kopar, cevap kaybolur. Sonuç belirsizdir.</summary>
        ConnectionLost = 5
    }
}
