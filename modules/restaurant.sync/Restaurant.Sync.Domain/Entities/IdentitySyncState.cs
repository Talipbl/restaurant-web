using Restaurant.Shared.Organizations;
using System;
using Volo.Abp;
using Volo.Abp.Domain.Entities.Auditing;
using Volo.Abp.MultiTenancy;

namespace Restaurant.Sync.Entities
{
    /// <summary>
    /// Kutunun kimlik senkron durumu. Şube başına TEK satır.
    ///
    /// <para>
    /// Katalog durumundan (<see cref="CatalogSyncState"/>) AYRI tutulur, aynı satıra bir kanal
    /// kolonu eklenmez. Sebep operasyonel: "katalog ne kadar bayat" ile "kullanıcı listesi ne
    /// kadar bayat" farklı sonuçlar doğurur — ilki yanlış fiyat, ikincisi iptal edilmiş bir
    /// kullanıcının hâlâ giriş yapabilmesidir. İkisinin tek satırda birleşmesi, birinin
    /// başarısızlığının diğerinin sayaçlarını sıfırlamasına yol açardı.
    /// </para>
    ///
    /// <para>
    /// Tablo ortak şemada durur ama <b>bulut veritabanında boş kalır</b>; senkron durumu kutunun
    /// kendi bilgisidir.
    /// </para>
    /// </summary>
    public class IdentitySyncState : FullAuditedAggregateRoot<Guid>, IMultiTenant, IMultiOrganizationUnit
    {
        public Guid? TenantId { get; set; }

        public Guid OrganizationUnitId { get; set; }

        /// <summary>
        /// Kutunun elindeki kullanıcı sürümü; bir sonraki istekte <c>Since</c> olarak gider.
        /// YALNIZCA snapshot atomik olarak uygulandıktan sonra ilerletilir.
        /// </summary>
        public DateTime? LastSyncedVersion { get; private set; }

        public Guid? FeedGeneration { get; private set; }

        public long? LastAppliedSequence { get; private set; }

        public DateTime? LastAttemptAt { get; private set; }

        /// <summary>Son BAŞARILI senkron. İptal gecikmesi bundan ölçülür.</summary>
        public DateTime? LastSuccessAt { get; private set; }

        public string? LastError { get; private set; }

        public int ConsecutiveFailureCount { get; private set; }

        /// <summary>
        /// Son başarılı turda kutunun çalıştırdığı yazılım sürümü. Sürüm değişince kanal bir kez
        /// tam eşitleme yapar: önceki sürümün tanımayıp atladığı veri yalnız tam veriyle gelir.
        /// </summary>
        public string? LastSyncedSoftwareVersion { get; private set; }

        protected IdentitySyncState() { }

        public IdentitySyncState(Guid id, Guid organizationUnitId) : base(id)
        {
            OrganizationUnitId = organizationUnitId;
        }

        /// <summary>Kutunun yazılım sürümü son başarılı turdakinden farklı mı (hiç kaydedilmemişse de farklıdır).</summary>
        public bool IsSoftwareVersionChanged(string? currentVersion) =>
            SyncSoftwareVersion.IsChanged(
                LastSyncedSoftwareVersion, currentVersion, IdentitySyncStateConsts.MaxSoftwareVersionLength);

        public void RecordSoftwareVersion(string? currentVersion) =>
            LastSyncedSoftwareVersion = SyncSoftwareVersion.Normalize(
                currentVersion, IdentitySyncStateConsts.MaxSoftwareVersionLength);

        /// <summary>
        /// Başarılı senkronu kaydeder. Sürüm GERİYE ALINMAZ; bulutun saati sıçrasa bile kutu
        /// elindekinden eski bir sürüme dönmemelidir.
        /// </summary>
        public void RecordSuccess(DateTime now, DateTime version)
        {
            if (LastSyncedVersion.HasValue && version < LastSyncedVersion.Value)
            {
                throw new BusinessException(SyncErrorCodes.IdentityVersionWentBackwards)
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
                throw new BusinessException(SyncErrorCodes.IdentitySequenceWentBackwards)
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
        /// elindeki son bilinen kullanıcı listesiyle çalışmaya devam eder — ADR'de kabul edilmiş
        /// iptal gecikmesi tam olarak budur.
        /// </summary>
        public void RecordFailure(DateTime now, string? error)
        {
            LastAttemptAt = now;
            LastError = Truncate(error);
            ConsecutiveFailureCount++;
        }

        /// <summary>
        /// Kimlik verisi bayat mı. Bayatlık girişi DURDURMAZ; yönetici ekranında görünür olması
        /// için ölçülür: kesintide son bilinen kimlik durumu geçerli kalır.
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

            return error!.Length > IdentitySyncStateConsts.MaxErrorLength
                ? error.Substring(0, IdentitySyncStateConsts.MaxErrorLength)
                : error;
        }
    }

    public static class IdentitySyncStateConsts
    {
        public const int MaxErrorLength = 1024;
        public const int MaxSoftwareVersionLength = 64;
    }
}
