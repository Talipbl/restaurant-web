using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using Volo.Abp.Auditing;

namespace Restaurant.Sync.Dtos
{
    /// <summary>
    /// bkz. REST-326 - kutunun yapılandırma anlık görüntüsünü istediği gövde.
    ///
    /// <para>
    /// Kiracı ve şube İSTEKTE TAŞINMAZ; bulut onları kutunun kaydından çözer. Taşınsaydı
    /// çalınmış bir kutu sırrı başka bir şubenin yapılandırmasını açardı (katalog ve kimlik
    /// kanallarıyla aynı sözleşme).
    /// </para>
    /// </summary>
    public class ConfigurationSyncRequestDto
    {
        [Required]
        public Guid BoxId { get; set; }

        /// <summary>Kutunun kimlik sırrı; kullanıcı oturumu yoktur.</summary>
        [Required]
        [DisableAuditing]
        public string Credential { get; set; } = string.Empty;

        /// <summary>
        /// Kutunun konuştuğu sözleşme sürümü. Bulut desteklemediği bir sürüm görürse snapshot
        /// üretmez; yarım anlaşılan yapılandırma hiç uygulanmamış olandan tehlikelidir.
        /// </summary>
        public int ProtocolVersion { get; set; } = Configuration.ConfigurationSyncConsts.ProtocolVersion;

        /// <summary>
        /// Kutunun UYGULADIĞI snapshot'ın özeti. Bulut aynı özeti hesaplarsa gövdeyi doldurmaz
        /// (<see cref="ConfigurationSnapshotDto.IsUnchanged"/>) — yapılandırma nadiren değişir,
        /// her turda tam gövde göndermek şube hattını boşuna yorar.
        /// </summary>
        public string? KnownHash { get; set; }
    }

    /// <summary>
    /// bkz. REST-326 - kutuya inen yapılandırma anlık görüntüsü.
    ///
    /// <para>
    /// <b>Bu kanal DELTA DEĞİL, AYNA taşır</b> ve bu bilinçli bir karardır. Deltanın iki ön
    /// koşulu da burada yok: (1) ABP bir ayarı varsayılan değerine döndürdüğünde satırı SİLER,
    /// yani "değişti" sinyali üretecek bir satır kalmaz; (2) <c>Setting</c> ve
    /// <c>FeatureValue</c> güvenilir bir değişiklik damgası taşımaz. Zaman damgasına dayalı bir
    /// delta, tam da "ayar varsayılana döndürüldü" durumunu kaçırırdı — REST-328'de katalogda
    /// tarif edilen tuzağın aynısı. Yapılandırma kümesi küçük olduğu için (birkaç düzine satır)
    /// tamamını taşımanın bedeli yok; karşılığında tombstone, boşluk algılama ve full-resync
    /// mekanizmalarının hiçbirine ihtiyaç kalmıyor: <b>her snapshot zaten tam kurtarmadır.</b>
    /// </para>
    /// </summary>
    public class ConfigurationSnapshotDto
    {
        /// <summary>Kutu tanındı mı. Tanınmayan kutuya istisna değil, <c>false</c> döner.</summary>
        public bool Accepted { get; set; }

        /// <summary>Kutunun kimliği iptal edilmiş mi; "ulaşamıyorum"dan ayrı bir durumdur.</summary>
        public bool IsRevoked { get; set; }

        /// <summary>
        /// Kanal bu kiracıda açık mı (bkz. <c>SyncSettings.ConfigurationSyncEnabled</c>).
        /// <b>Bayrak BULUTTA değerlendirilir</b>, kutuda değil: kutuda değerlendirilseydi
        /// bayrağın kendisi de bir ayar olduğu için, kanalı açmak için kanalın çalışıyor olması
        /// gerekirdi.
        /// </summary>
        public bool IsEnabled { get; set; }

        public int ProtocolVersion { get; set; } = Configuration.ConfigurationSyncConsts.ProtocolVersion;

        public DateTime ServerTime { get; set; }

        /// <summary>
        /// Snapshot'ın üretildiği an. İçerik kimliği değil, MONOTONLUK ölçüsüdür: kutu
        /// elindekinden eski bir sürüme dönmez. İçeriğin kimliği <see cref="Hash"/>'tir.
        /// </summary>
        public DateTime Version { get; set; }

        /// <summary>
        /// İçeriğin deterministik özeti. Kutu bunu uyguladıktan sonra saklar ve bir sonraki
        /// istekte <c>KnownHash</c> olarak gönderir.
        /// </summary>
        public string Hash { get; set; } = string.Empty;

        /// <summary>
        /// Kutunun bildirdiği özet bulutunkiyle aynı; gövde BOŞ gelir ve uygulanacak bir şey
        /// yoktur. Bu, "yapılandırma yok" ile karıştırılmamalıdır - ayrımı bu bayrak taşır.
        /// </summary>
        public bool IsUnchanged { get; set; }

        /// <summary>Kiracı düzeyi ABP ayarları (kapsam: <c>ConfigurationSyncConsts.SettingNamePrefixes</c>).</summary>
        public List<ConfigurationSettingDto> Settings { get; set; } = new();

        /// <summary>Kiracı düzeyi ABP feature değerleri.</summary>
        public List<ConfigurationFeatureDto> Features { get; set; } = new();

        /// <summary>
        /// Şubenin güvenlik ayarı. <c>null</c> ise bulutta satır YOKTUR ve kutudaki satır
        /// silinir — ayna semantiği budur; kutu varsayılana döner.
        /// </summary>
        public ConfigurationBranchSecurityDto? BranchSecurity { get; set; }

        /// <summary>Şubenin iş günü ayarı. <c>null</c> ise kutudaki satır silinir.</summary>
        public ConfigurationBranchDayDto? BranchDay { get; set; }
    }

    public class ConfigurationSettingDto
    {
        public string Name { get; set; } = string.Empty;

        /// <summary>
        /// Ayarın kiracı düzeyindeki DEĞERİ. <c>null</c> bir satırın var olup boş değer taşıması
        /// demektir; "satır yok" durumu listede hiç bulunmamakla ifade edilir.
        /// </summary>
        public string? Value { get; set; }
    }

    public class ConfigurationFeatureDto
    {
        public string Name { get; set; } = string.Empty;

        public string? Value { get; set; }
    }

    public class ConfigurationBranchSecurityDto
    {
        public int InactivityLockTimeoutMinutes { get; set; }
    }

    public class ConfigurationBranchDayDto
    {
        public int DayStartHour { get; set; }
    }
}
