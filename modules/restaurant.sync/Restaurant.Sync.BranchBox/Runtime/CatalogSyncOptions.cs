using System;

namespace Restaurant.Sync.Runtime
{
    /// <summary>
    /// bkz. REST-296 - kutunun katalog senkron ayarları.
    ///
    /// Kiracı ve şube burada da duruyor ama YAPILANDIRMADAN OKUNMAZ: host bunları
    /// <c>BranchBoxOptions</c>'tan doldurur (aynı desen için bkz. <c>DeviceWorkerOptions</c>,
    /// REST-310). Ayrı ayrı yazılabilseydi iki değerin ayrışması kutunun yanlış şubenin
    /// kataloğunu çekmesi demek olurdu.
    /// </summary>
    public class CatalogSyncOptions
    {
        public const string SectionName = "BranchBox:CatalogSync";

        /// <summary>Kutunun kiracısı. <c>null</c> host demektir; host tarafından doldurulur.</summary>
        public Guid? TenantId { get; set; }

        /// <summary>Kutunun şubesi; senkron durumu ve şube daraltması buna bağlı.</summary>
        public Guid OrganizationUnitId { get; set; }

        /// <summary>
        /// Bulutun kök adresi (ör. <c>https://merkez.ornek.com</c>). Boşsa senkron KAPALIDIR;
        /// kutu elindeki katalogla çalışmaya devam eder. Kurulum sırasında henüz provizyonlanmamış
        /// bir kutunun açılışta patlaması istenmiyor.
        /// </summary>
        public string? CloudBaseUrl { get; set; }

        /// <summary>Kutunun bulut kimliği. Boşsa senkron kapalıdır.</summary>
        public Guid? BoxId { get; set; }

        /// <summary>Provizyonda alınan kutu sırrı. Yapılandırmada durur, loglanmaz.</summary>
        public string? Credential { get; set; }

        /// <summary>Senkron denemeleri arası süre.</summary>
        public TimeSpan Interval { get; set; } = TimeSpan.FromMinutes(5);

        /// <summary>
        /// Başarısızlıktan sonraki ilk bekleme; üst üste hatada üstel olarak
        /// <see cref="MaxRetryDelay"/>'e kadar büyür. İnternet kesikken bulutu saniyede bir
        /// denemek ne kutuya ne buluta bir şey kazandırır.
        /// </summary>
        public TimeSpan BaseRetryDelay { get; set; } = TimeSpan.FromSeconds(30);

        public TimeSpan MaxRetryDelay { get; set; } = TimeSpan.FromMinutes(15);

        /// <summary>
        /// Bu süreden eski katalog "bayat" sayılır ve UYARI üretir - satış DURMAZ. Çevrimdışı
        /// olmak bozuk olmak değildir (bkz. ADR.md → iki kesinti türü).
        /// </summary>
        public TimeSpan StaleThreshold { get; set; } = TimeSpan.FromHours(24);

        /// <summary>Tek bir HTTP isteğinin zaman aşımı.</summary>
        public TimeSpan RequestTimeout { get; set; } = TimeSpan.FromSeconds(60);

        /// <summary>
        /// <c>HasMore</c> geldiğinde tek turda yapılacak azami ardışık istek. Sınır, hatalı bir
        /// sunucu cevabının kutuyu sonsuz döngüye sokmasını engeller.
        /// </summary>
        public int MaxPagesPerRun { get; set; } = 50;

        public bool IsConfigured =>
            !string.IsNullOrWhiteSpace(CloudBaseUrl)
            && BoxId.HasValue
            && BoxId.Value != Guid.Empty
            && !string.IsNullOrWhiteSpace(Credential);
    }
}
