using Restaurant.Shared.Organizations;
using System;
using Volo.Abp;
using Volo.Abp.Domain.Entities.Auditing;
using Volo.Abp.MultiTenancy;

namespace Restaurant.Sync.Entities
{
    /// <summary>
    /// Kutunun katalog senkron durumu. Şube başına TEK satır.
    ///
    /// Tablo ortak şemada durur ama <b>bulut veritabanında boş kalır</b>: senkron durumu kutunun
    /// kendi bilgisidir, bulut onu heartbeat'ten öğrenir (aynı desen için bkz. ADR.md → Cihaz ve
    /// komut tablolarının yeri).
    ///
    /// Bir ayar olarak değil entity olarak tutulmasının sebebi somut: "katalog ne kadar bayat"
    /// sorusu operasyonel bir sağlık göstergesidir ve denetim izi ister - son başarılı senkron,
    /// son hata ve üst üste kaç denemenin başarısız olduğu görülebilmelidir. Ayarlarda bunların
    /// hiçbiri tarihlenmez.
    /// </summary>
    public class CatalogSyncState : FullAuditedAggregateRoot<Guid>, IMultiTenant, IMultiOrganizationUnit
    {
        public Guid? TenantId { get; set; }

        public Guid OrganizationUnitId { get; set; }

        /// <summary>
        /// Kutunun elindeki katalog sürümü; bir sonraki istekte <c>Since</c> olarak gider.
        /// <c>null</c> ise hiç senkron olmamıştır ve ilk tur TAM katalog çeker.
        ///
        /// Bu alan YALNIZCA snapshot atomik olarak uygulandıktan sonra ilerletilir. Yarım
        /// uygulanmış bir katalogla ilerletilirse aradaki değişiklikler sessizce kaybolur ve
        /// şube yanlış fiyatla satmaya devam eder.
        /// </summary>
        public DateTime? LastSyncedVersion { get; private set; }

        /// <summary>Sequence feed nesli. Null ise kutu zaman damgası (legacy) yolundadır.</summary>
        public Guid? FeedGeneration { get; private set; }

        /// <summary>Projection ve inbox ile aynı transaction'da uygulanan son feed sırası.</summary>
        public long? LastAppliedSequence { get; private set; }

        /// <summary>Son deneme (başarılı ya da değil). "Bulutla en son ne zaman konuştuk" sorusu.</summary>
        public DateTime? LastAttemptAt { get; private set; }

        /// <summary>Son BAŞARILI senkron. Katalog yaşı bundan hesaplanır.</summary>
        public DateTime? LastSuccessAt { get; private set; }

        public string? LastError { get; private set; }

        /// <summary>
        /// Üst üste başarısız deneme sayısı. Tek bir hata normaldir (internet kesildi); artan
        /// sayaç kalıcı bir sorunun göstergesidir.
        /// </summary>
        public int ConsecutiveFailureCount { get; private set; }

        /// <summary>
        /// Son başarılı turda kutunun çalıştırdığı yazılım sürümü. Sürüm değişince kanal bir kez
        /// tam eşitleme yapar: önceki sürümün tanımayıp atladığı veri yalnız tam veriyle gelir.
        /// </summary>
        public string? LastSyncedSoftwareVersion { get; private set; }

        protected CatalogSyncState() { }

        public CatalogSyncState(Guid id, Guid organizationUnitId) : base(id)
        {
            OrganizationUnitId = organizationUnitId;
        }

        /// <summary>Kutunun yazılım sürümü son başarılı turdakinden farklı mı (hiç kaydedilmemişse de farklıdır).</summary>
        public bool IsSoftwareVersionChanged(string? currentVersion) =>
            SyncSoftwareVersion.IsChanged(
                LastSyncedSoftwareVersion, currentVersion, CatalogSyncStateConsts.MaxSoftwareVersionLength);

        public void RecordSoftwareVersion(string? currentVersion) =>
            LastSyncedSoftwareVersion = SyncSoftwareVersion.Normalize(
                currentVersion, CatalogSyncStateConsts.MaxSoftwareVersionLength);

        /// <summary>
        /// Başarılı senkronu kaydeder. Sürüm GERİYE ALINMAZ: bulutun saati sıçrasa bile kutu
        /// elindekinden eski bir sürüme dönmemelidir - dönseydi aynı delta sonsuza dek yeniden
        /// çekilir, üstelik "yeni" sanılırdı (bkz. ADR.md → saat sıçraması alarm üretir).
        /// </summary>
        public void RecordSuccess(DateTime now, DateTime version)
        {
            if (LastSyncedVersion.HasValue && version < LastSyncedVersion.Value)
            {
                throw new BusinessException(SyncErrorCodes.CatalogVersionWentBackwards)
                    .WithData("Current", LastSyncedVersion.Value)
                    .WithData("Incoming", version);
            }

            LastSyncedVersion = version;
            LastAttemptAt = now;
            LastSuccessAt = now;
            LastError = null;
            ConsecutiveFailureCount = 0;
        }

        public void RecordFeedSuccess(DateTime now, Guid generation, long sequence)
        {
            if (FeedGeneration.HasValue && FeedGeneration.Value == generation &&
                LastAppliedSequence.HasValue && sequence < LastAppliedSequence.Value)
            {
                throw new BusinessException(SyncErrorCodes.CatalogSequenceWentBackwards)
                    .WithData("Current", LastAppliedSequence.Value)
                    .WithData("Incoming", sequence);
            }

            FeedGeneration = generation;
            LastAppliedSequence = sequence;
            LastAttemptAt = now;
            LastSuccessAt = now;
            LastError = null;
            ConsecutiveFailureCount = 0;
        }

        /// <summary>
        /// Başarısız denemeyi kaydeder. <see cref="LastSyncedVersion"/>'a DOKUNULMAZ: kutu
        /// elindeki tutarlı katalogla satmaya devam eder, çevrimdışı olmak bozuk olmak değildir.
        /// </summary>
        public void RecordFailure(DateTime now, string? error)
        {
            LastAttemptAt = now;
            LastError = Truncate(error);
            ConsecutiveFailureCount++;
        }

        /// <summary>
        /// Katalog bayat mı. Bayatlık satışı DURDURMAZ, uyarı üretir: internet kesikken şube
        /// çalışmaya devam eder ve kasiyerin yapabileceği bir şey yoktur (bkz. ADR.md → iki
        /// kesinti türü).
        /// </summary>
        public bool IsStale(DateTime now, TimeSpan threshold)
        {
            if (!LastSuccessAt.HasValue)
            {
                // Hiç senkron olmamış kutu bayattır: elinde katalog yok.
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

            return error!.Length > CatalogSyncStateConsts.MaxErrorLength
                ? error.Substring(0, CatalogSyncStateConsts.MaxErrorLength)
                : error;
        }
    }

    public static class CatalogSyncStateConsts
    {
        public const int MaxErrorLength = 1024;
        public const int MaxSoftwareVersionLength = 64;
    }
}
