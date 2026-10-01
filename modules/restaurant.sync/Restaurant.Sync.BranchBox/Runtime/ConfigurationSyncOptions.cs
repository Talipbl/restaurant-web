using System;

namespace Restaurant.Sync.Runtime
{
    /// <summary>
    /// bkz. REST-326 - kutunun yapılandırma senkron ayarları.
    ///
    /// <para>
    /// <see cref="CatalogSyncOptions"/> ile aynı desen: kiracı ve şube yapılandırmadan
    /// OKUNMAZ, host <c>BranchBoxOptions</c>'tan doldurur. Ayrı ayrı yazılabilseydi iki değerin
    /// ayrışması kutunun yanlış şubenin yapılandırmasını uygulaması demek olurdu.
    /// </para>
    /// </summary>
    public class ConfigurationSyncOptions
    {
        public const string SectionName = "BranchBox:ConfigurationSync";

        public Guid? TenantId { get; set; }

        public Guid OrganizationUnitId { get; set; }

        /// <summary>Bulutun kök adresi. Boşsa kanal KAPALIDIR; kutu elindeki ayarlarla çalışır.</summary>
        public string? CloudBaseUrl { get; set; }

        /// <summary>
        /// Senkron denemeleri arası süre. Kataloğunkinden (5 dk) daha SIK olmasının sebebi
        /// bant genişliği değil gecikmedir: değişmediğinde gövde hiç taşınmıyor (özet
        /// karşılaştırması), ama "azami PIN denemesi" gibi bir güvenlik parametresinin şubeye
        /// ulaşması için beş dakika beklemek gereksiz.
        /// </summary>
        public TimeSpan Interval { get; set; } = TimeSpan.FromMinutes(2);

        /// <summary>
        /// Bulut "kanal kapalı" dediğinde beklenecek süre. Bayrak kapalıyken dakikada bir
        /// yoklamanın kimseye faydası yok; açıldığında da yarım saat beklenmemeli.
        /// </summary>
        public TimeSpan DisabledPollInterval { get; set; } = TimeSpan.FromMinutes(15);

        /// <summary>Kalıcı kimlik henüz oluşmadığında yeniden kontrol süresi.</summary>
        public TimeSpan ProvisioningPollInterval { get; set; } = TimeSpan.FromSeconds(30);

        public TimeSpan BaseRetryDelay { get; set; } = TimeSpan.FromSeconds(30);

        public TimeSpan MaxRetryDelay { get; set; } = TimeSpan.FromMinutes(15);

        /// <summary>
        /// Bu süreden eski yapılandırma "bayat" sayılır ve UYARI üretir - satış DURMAZ.
        /// Çevrimdışı olmak bozuk olmak değildir (bkz. ADR.md → iki kesinti türü).
        /// </summary>
        public TimeSpan StaleThreshold { get; set; } = TimeSpan.FromHours(24);

        public TimeSpan RequestTimeout { get; set; } = TimeSpan.FromSeconds(60);

        public bool IsConfigured => !string.IsNullOrWhiteSpace(CloudBaseUrl);
    }
}
