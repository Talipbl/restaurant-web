using Restaurant.Devices.Enums;
using System;
using System.Threading;
using System.Threading.Tasks;

namespace Restaurant.Devices.Adapters
{
    /// <summary>
    /// Tüm cihaz adaptörlerinin ortak sözleşmesi. Adaptör "aptal" olmak zorundadır: iş kuralı
    /// bilmez, ne basılacağına/ne kadar tahsil edileceğine karar vermez, yeniden deneme
    /// politikası uygulamaz. Yalnızca kendisine verilen komutu cihazın diline çevirir ve ne
    /// olduğunu dürüstçe raporlar.
    ///
    /// Özellikle: adaptör KENDİ İÇİNDE RETRY YAPMAZ. Bir cihaz komutunun tekrarlanıp
    /// tekrarlanmayacağı, idempotency anahtarını ve kuyruğu gören üst katmanın kararıdır
    /// (bkz. REST-281). Adaptörün sessizce ikinci kez denemesi, üst katmanın "tek komut
    /// gönderdim" varsayımını bozar ve ödemede çift tahsilat üretir.
    /// </summary>
    public interface IDeviceAdapter
    {
        /// <summary>
        /// Cihaz türü. Kutu ile bulut AYNI enum'u kullanır (<see cref="DeviceKind"/>): adaptörün
        /// kendi türü olsaydı, kutuya yeni bir cihaz sınıfı eklemek iki yerde eşlenmesi gereken
        /// ikinci bir liste doğururdu ve iki listenin ayrışması sessiz bir yönlendirme hatası
        /// olurdu (bkz. REST-310).
        /// </summary>
        DeviceKind Kind { get; }

        /// <summary>Bu adaptörün sürücüsünü tanımlayan sabit anahtar (ör. "escpos-network", "simulator").</summary>
        string DriverKey { get; }

        /// <summary>
        /// Cihazın erişilebilirliğini yoklar. Sağlık görünümü ve kurulum doğrulaması bunu kullanır.
        /// Yoklama komut ÇALIŞTIRMAZ — para çekmecesini açmaz, fiş bastırmaz.
        /// </summary>
        Task<DeviceHealth> ProbeAsync(CancellationToken cancellationToken = default);
    }

    /// <summary>Bir cihazın o anki erişilebilirlik durumu.</summary>
    public class DeviceHealth
    {
        public bool IsReachable { get; init; }

        /// <summary>Erişilebilir ama çalışmaya hazır değil (ör. kâğıt bitmiş) — bu durumda uyarı verilir, satış durdurulmaz.</summary>
        public bool IsReady { get; init; }

        public string? Detail { get; init; }

        public DateTime CheckedAt { get; init; }

        public static DeviceHealth Ready(DateTime checkedAt)
            => new() { IsReachable = true, IsReady = true, CheckedAt = checkedAt };

        public static DeviceHealth NotReady(DateTime checkedAt, string detail)
            => new() { IsReachable = true, IsReady = false, Detail = detail, CheckedAt = checkedAt };

        public static DeviceHealth Unreachable(DateTime checkedAt, string? detail = null)
            => new() { IsReachable = false, IsReady = false, Detail = detail, CheckedAt = checkedAt };
    }
}
