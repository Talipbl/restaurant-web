using Restaurant.Shared.Organizations;
using System;
using Volo.Abp;
using Volo.Abp.Domain.Entities.Auditing;
using Volo.Abp.MultiTenancy;

namespace Restaurant.Sync.Entities
{
    /// <summary>
    /// Kutunun yapılandırma senkron durumu. Şube başına TEK satır.
    ///
    /// <para>
    /// <see cref="CatalogSyncState"/> ile aynı gerekçe ve aynı yerleşim: tablo ortak şemadadır
    /// ama <b>bulut veritabanında boş kalır</b>; senkron durumu kutunun kendi bilgisidir.
    /// </para>
    ///
    /// <para>
    /// Kataloğa göre tek farkı <see cref="AppliedHash"/>: bu kanal delta değil AYNA taşıdığı
    /// için "elimde hangi sürüm var" sorusunun cevabı bir zaman damgası değil, İÇERİĞİN
    /// ÖZETİdir. Damga yalnız monotonluk için tutulur (saat sıçramasına karşı).
    /// </para>
    /// </summary>
    public class ConfigurationSyncState : FullAuditedAggregateRoot<Guid>, IMultiTenant, IMultiOrganizationUnit
    {
        public Guid? TenantId { get; set; }

        public Guid OrganizationUnitId { get; set; }

        /// <summary>
        /// UYGULANMIŞ yapılandırmanın özeti; bir sonraki istekte <c>KnownHash</c> olarak gider.
        /// <c>null</c> ise kanal hiç uygulanmamıştır ve ilk tur tam gövde çeker.
        ///
        /// Bu alan YALNIZCA snapshot atomik olarak uygulandıktan ve özeti yerel olarak
        /// doğrulandıktan sonra yazılır. Yarım uygulanmış bir yapılandırmayla yazılsaydı kutu
        /// "güncelim" der, oysa ayarların bir kısmı eski kalırdı.
        /// </summary>
        public string? AppliedHash { get; private set; }

        /// <summary>
        /// Uygulanan snapshot'ın üretim anı. İçerik kimliği DEĞİLDİR (o <see cref="AppliedHash"/>),
        /// yalnız geriye gitmeyi engellemek için tutulur.
        /// </summary>
        public DateTime? LastSyncedVersion { get; private set; }

        /// <summary>Son deneme (başarılı ya da değil).</summary>
        public DateTime? LastAttemptAt { get; private set; }

        /// <summary>Son BAŞARILI senkron; yapılandırma yaşı bundan hesaplanır.</summary>
        public DateTime? LastSuccessAt { get; private set; }

        public string? LastError { get; private set; }

        public int ConsecutiveFailureCount { get; private set; }

        /// <summary>
        /// Son başarılı turda kutunun çalıştırdığı yazılım sürümü. Sürüm değişince kanal bir kez
        /// tam eşitleme yapar: önceki sürümün tanımayıp atladığı veri yalnız tam veriyle gelir.
        /// </summary>
        public string? LastSyncedSoftwareVersion { get; private set; }

        protected ConfigurationSyncState() { }

        public ConfigurationSyncState(Guid id, Guid organizationUnitId) : base(id)
        {
            OrganizationUnitId = organizationUnitId;
        }

        /// <summary>Kutunun yazılım sürümü son başarılı turdakinden farklı mı (hiç kaydedilmemişse de farklıdır).</summary>
        public bool IsSoftwareVersionChanged(string? currentVersion) =>
            SyncSoftwareVersion.IsChanged(
                LastSyncedSoftwareVersion, currentVersion, ConfigurationSyncStateConsts.MaxSoftwareVersionLength);

        public void RecordSoftwareVersion(string? currentVersion) =>
            LastSyncedSoftwareVersion = SyncSoftwareVersion.Normalize(
                currentVersion, ConfigurationSyncStateConsts.MaxSoftwareVersionLength);

        /// <summary>
        /// Başarılı uygulamayı kaydeder. Sürüm GERİYE ALINMAZ: bulutun saati sıçrasa bile kutu
        /// elindekinden eski bir sürüme dönmemelidir (katalogla aynı kural).
        /// </summary>
        public void RecordSuccess(DateTime now, DateTime version, string hash)
        {
            if (LastSyncedVersion.HasValue && version < LastSyncedVersion.Value)
            {
                throw new BusinessException(SyncErrorCodes.ConfigurationVersionWentBackwards)
                    .WithData("Current", LastSyncedVersion.Value)
                    .WithData("Incoming", version);
            }

            AppliedHash = hash;
            LastSyncedVersion = version;
            LastAttemptAt = now;
            LastSuccessAt = now;
            LastError = null;
            ConsecutiveFailureCount = 0;
        }

        /// <summary>
        /// Bulut "değişmedi" dedi: uygulanacak bir şey yok ama kanal SAĞLIKLI. Özet ve sürüm
        /// korunur, yalnız tazelik bilgisi ilerler — aksi hâlde hiç değişmeyen bir yapılandırma
        /// bir gün sonra "bayat" görünürdü.
        /// </summary>
        public void RecordUnchanged(DateTime now)
        {
            LastAttemptAt = now;
            LastSuccessAt = now;
            LastError = null;
            ConsecutiveFailureCount = 0;
        }

        /// <summary>
        /// Kanal kiracıda KAPALI. Bu ne başarıdır ne hata: <see cref="LastSuccessAt"/>'e
        /// dokunulmaz (uygulanmış bir yapılandırma yok), ama daha önce biriken hata temizlenir.
        /// Temizlenmezse aktivasyondan ÖNCE (kutu henüz Active değilken) alınan "Kutu tanınmadı"
        /// hataları kapalı kanalda sonsuza dek kalır ve kutu bulutta "bağlı değil" görünür.
        /// </summary>
        /// <returns>Temizlenecek bir hata vardı mı.</returns>
        public bool ClearFailure()
        {
            if (ConsecutiveFailureCount == 0 && LastError == null)
            {
                return false;
            }

            LastError = null;
            ConsecutiveFailureCount = 0;

            return true;
        }

        /// <summary>
        /// Başarısız denemeyi kaydeder. <see cref="AppliedHash"/> ve
        /// <see cref="LastSyncedVersion"/>'a DOKUNULMAZ: kutu elindeki tutarlı yapılandırmayla
        /// satmaya devam eder, çevrimdışı olmak bozuk olmak değildir.
        /// </summary>
        public void RecordFailure(DateTime now, string? error)
        {
            LastAttemptAt = now;
            LastError = Truncate(error);
            ConsecutiveFailureCount++;
        }

        /// <summary>
        /// Yapılandırma bayat mı. Bayatlık satışı DURDURMAZ, uyarı üretir (katalogla aynı ilke).
        /// </summary>
        public bool IsStale(DateTime now, TimeSpan threshold)
        {
            if (!LastSuccessAt.HasValue)
            {
                return true;
            }

            return now - LastSuccessAt.Value > threshold;
        }

        public TimeSpan? GetAge(DateTime now)
        {
            return LastSuccessAt.HasValue ? now - LastSuccessAt.Value : null;
        }

        private static string? Truncate(string? error)
        {
            if (error.IsNullOrWhiteSpace())
            {
                return null;
            }

            return error!.Length > ConfigurationSyncStateConsts.MaxErrorLength
                ? error.Substring(0, ConfigurationSyncStateConsts.MaxErrorLength)
                : error;
        }
    }

    public static class ConfigurationSyncStateConsts
    {
        public const int MaxErrorLength = 1024;
        public const int MaxSoftwareVersionLength = 64;

        /// <summary>SHA-256'nın onaltılık gösterimi.</summary>
        public const int MaxHashLength = 64;
    }
}
