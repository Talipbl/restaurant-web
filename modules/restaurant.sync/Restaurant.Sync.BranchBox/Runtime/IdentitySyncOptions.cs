using System;

namespace Restaurant.Sync.Runtime
{
    /// <summary>
    /// bkz. REST-297 - kimlik senkron kanalının ayarları.
    ///
    /// Kataloğunkinden ayrı bir bölümde durur çünkü <see cref="Interval"/>'in anlamı farklıdır:
    /// katalogda gecikme yanlış fiyat, burada iptal edilmiş bir kullanıcının hâlâ giriş
    /// yapabilmesidir. İki kanalın aynı aralığı paylaşması, güvenlik gecikmesini katalog
    /// yüküne bağımlı kılardı.
    /// </summary>
    public class IdentitySyncOptions
    {
        public const string SectionName = "BranchBox:IdentitySync";

        /// <summary>Kutunun bağlı olduğu kiracı; kutu yapılandırmasından gelir.</summary>
        public Guid? TenantId { get; set; }

        /// <summary>Kutunun şubesi; kutu yapılandırmasından gelir.</summary>
        public Guid OrganizationUnitId { get; set; }

        /// <summary>Bulut adresi. Boşsa kanal kapalıdır.</summary>
        public string? CloudBaseUrl { get; set; }

        /// <summary>
        /// Senkron denemeleri arası süre. Varsayılan 30 sn: kullanıcı iptali bağlantı varken en geç
        /// 60 sn içinde kutuda etkili olmalı ve tek bir turun kaçırılması bu bütçeyi aşmamalı.
        /// </summary>
        public TimeSpan Interval { get; set; } = TimeSpan.FromSeconds(30);

        /// <summary>Kalıcı kimlik henüz oluşmadığında yeniden kontrol süresi.</summary>
        public TimeSpan ProvisioningPollInterval { get; set; } = TimeSpan.FromSeconds(30);

        /// <summary>Başarısızlıktan sonraki ilk bekleme; üst üste hatada üstel olarak büyür.</summary>
        public TimeSpan BaseRetryDelay { get; set; } = TimeSpan.FromSeconds(15);

        public TimeSpan MaxRetryDelay { get; set; } = TimeSpan.FromMinutes(5);

        /// <summary>
        /// Bu süreden eski kimlik verisi bayat sayılır ve yönetici ekranında görünür. Katalogdan
        /// KISA: 24 saatlik bir iptal gecikmesi kabul edilemez, 24 saatlik bir fiyat gecikmesi
        /// katlanılabilir.
        /// </summary>
        public TimeSpan StaleThreshold { get; set; } = TimeSpan.FromHours(1);

        public TimeSpan RequestTimeout { get; set; } = TimeSpan.FromSeconds(60);

        /// <summary>Tur başına azami sayfa; sonsuz döngüye karşı üst sınır.</summary>
        public int MaxPagesPerRun { get; set; } = 50;

        public bool IsConfigured => !string.IsNullOrWhiteSpace(CloudBaseUrl);
    }
}
