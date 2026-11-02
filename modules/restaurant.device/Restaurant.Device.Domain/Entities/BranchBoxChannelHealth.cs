using Restaurant.Devices.ChannelHealth;
using Restaurant.Shared.Organizations;
using System;
using Volo.Abp.Domain.Entities;
using Volo.Abp.MultiTenancy;

namespace Restaurant.Devices.Entities
{
    /// <summary>
    /// Bir kutunun TEK bir kanal için son bildirdiği olgular (bulut projeksiyonu).
    ///
    /// <para>
    /// <b>Neden <see cref="BranchBox"/> üzerinde kolon değil:</b> sekiz kanalın her biri on kadar
    /// alan taşır; aggregate'a seksen kolon eklemek onu şişirir ve "hangi şubelerde kimlik kanalı
    /// bayat" sorusunu sorgulanamaz yapar. Satır başına kanal, şemayı değiştirmeden genişler.
    /// </para>
    ///
    /// <para>
    /// <b>Durum SAKLANMAZ:</b> hedefe ve okuma anına bağlıdır, saklansaydı bayatlardı. Burada yalnız
    /// olgular ve bulut saatiyle alım zamanı durur; durum <c>BranchBoxChannelHealthEvaluator</c>'da hesaplanır.
    /// </para>
    ///
    /// <para>
    /// Eşzamanlılık damgası yok (<see cref="BasicAggregateRoot{TKey}"/>): tek yazar kutunun heartbeat'idir
    /// ve son yazan kazanır; damga sıradan bir yarışta heartbeat'i reddedip kutuyu çevrimdışı gösterirdi.
    /// </para>
    /// </summary>
    public class BranchBoxChannelHealth : BasicAggregateRoot<Guid>, IMultiTenant, IMultiOrganizationUnit
    {
        public Guid? TenantId { get; set; }

        public Guid OrganizationUnitId { get; set; }

        public Guid BranchBoxId { get; private set; }

        public BranchBoxChannel Channel { get; private set; }

        public int CapabilityVersion { get; private set; }

        public string? AppliedVersion { get; private set; }

        public long? AppliedSequence { get; private set; }

        public Guid? Generation { get; private set; }

        public DateTime? LastAttemptAt { get; private set; }

        public DateTime? LastSuccessAt { get; private set; }

        public long? AgeSeconds { get; private set; }

        public int ConsecutiveFailureCount { get; private set; }

        public string? ErrorCode { get; private set; }

        public string? ErrorSummary { get; private set; }

        public string? CorrelationId { get; private set; }

        /// <summary>Etkin hatanın ilk görüldüğü an, BULUT saatiyle. Hata temizlenince null olur.</summary>
        public DateTime? ErrorSince { get; private set; }

        public int PendingCount { get; private set; }

        public long? OldestPendingAgeSeconds { get; private set; }

        public int DeadLetterCount { get; private set; }

        public bool FullResyncRequired { get; private set; }

        /// <summary>Kutunun tanımadığı için atladığı kayıt sayısı; kutunun son raporundaki değer.</summary>
        public int SkippedRecordCount { get; private set; }

        /// <summary>Tanınmayan enum değeri taşıyıp olduğu gibi yazılan kayıt sayısı; kutunun son raporundaki değer.</summary>
        public int UnknownEnumRecordCount { get; private set; }

        /// <summary>
        /// Raporun buluta ulaştığı an, BULUT saatiyle. Bayatlık bununla ölçülür: kutunun saati
        /// yanlışsa bile "bu kanal ne zamandır raporlanmıyor" sorusunun cevabı değişmez.
        /// Kutu henüz raporlamadıysa (satır yalnız hedef için açıldıysa) null.
        /// </summary>
        public DateTime? ReportedAt { get; private set; }

        /// <summary>
        /// Ayna kanallarda (yapılandırma, tanım) bulutun bu kutuya EN SON sunduğu içerik özeti.
        /// Hedef kutudan değil buradan okunur; bkz. <c>RecordServedTarget</c>.
        /// </summary>
        public string? ServedTargetVersion { get; private set; }

        public DateTime? ServedTargetAt { get; private set; }

        protected BranchBoxChannelHealth()
        {
        }

        public BranchBoxChannelHealth(
            Guid id,
            Guid? tenantId,
            Guid organizationUnitId,
            Guid branchBoxId,
            BranchBoxChannel channel) : base(id)
        {
            TenantId = tenantId;
            OrganizationUnitId = organizationUnitId;
            BranchBoxId = branchBoxId;
            Channel = channel;
        }

        /// <summary>
        /// Kutunun raporunu uygular. Rapor TAM görüntüdür: gelmeyen hata alanı "hata yok"
        /// demektir, yani iyileşen kanalın etkin hatası burada temizlenir (geçmiş ayrıca tutulur).
        /// </summary>
        /// <returns>
        /// Hata/blokaj/yeniden eşitleme koşulu değiştiyse true — çağıran bunu geçmişe yazar.
        /// Sayaçların her heartbeat'te oynaması geçmiş üretmez; geçmiş "ne oldu" sorusu içindir.
        /// </returns>
        public bool ApplyReport(BranchBoxChannelReport report, DateTime now, out string? previousErrorCode)
        {
            previousErrorCode = ErrorCode;
            var previousCondition = GetCondition();

            CapabilityVersion = Math.Max(0, report.CapabilityVersion);
            AppliedVersion = Truncate(report.AppliedVersion, BranchBoxChannelHealthConsts.MaxAppliedVersionLength);
            AppliedSequence = report.AppliedSequence is < 0 ? null : report.AppliedSequence;
            Generation = report.Generation;
            LastAttemptAt = report.LastAttemptAt;
            LastSuccessAt = report.LastSuccessAt;
            AgeSeconds = report.AgeSeconds is < 0 ? null : report.AgeSeconds;
            ConsecutiveFailureCount = Math.Max(0, report.ConsecutiveFailureCount);
            ErrorCode = Truncate(report.ErrorCode, BranchBoxChannelHealthConsts.MaxErrorCodeLength);
            ErrorSummary = Truncate(report.ErrorSummary, BranchBoxChannelHealthConsts.MaxErrorSummaryLength);
            CorrelationId = Truncate(report.CorrelationId, BranchBoxChannelHealthConsts.MaxCorrelationIdLength);
            PendingCount = Math.Max(0, report.PendingCount);
            OldestPendingAgeSeconds = report.OldestPendingAgeSeconds is < 0 ? null : report.OldestPendingAgeSeconds;
            DeadLetterCount = Math.Max(0, report.DeadLetterCount);
            FullResyncRequired = report.FullResyncRequired;
            SkippedRecordCount = Math.Max(0, report.SkippedRecordCount);
            UnknownEnumRecordCount = Math.Max(0, report.UnknownEnumRecordCount);
            ReportedAt = now;

            if (!HasError)
            {
                ErrorSince = null;
            }
            else if (!previousCondition.HasError || previousErrorCode != ErrorCode)
            {
                ErrorSince = now;
            }

            return previousCondition != GetCondition();
        }

        /// <summary>
        /// Bulutun bu kutuya sunduğu ayna içeriğin özeti. Kutunun "hedefim şu"
        /// demesine güvenilmez; hedefi yalnız sunan taraf yazar.
        /// </summary>
        public void RecordServedTarget(string version, DateTime now)
        {
            ServedTargetVersion = Truncate(version, BranchBoxChannelHealthConsts.MaxAppliedVersionLength);
            ServedTargetAt = now;
        }

        /// <summary>Hedef geri çekildi; kanalın yetişeceği bir sürüm yok.</summary>
        public void ClearServedTarget(DateTime now)
        {
            ServedTargetVersion = null;
            ServedTargetAt = now;
        }

        public bool HasError => ErrorCode != null || ConsecutiveFailureCount > 0;

        private (bool HasError, string? ErrorCode, bool IsBlocked, bool FullResyncRequired) GetCondition() =>
            (HasError, ErrorCode, DeadLetterCount > 0, FullResyncRequired);

        private static string? Truncate(string? value, int maximumLength)
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                return null;
            }

            return value.Length <= maximumLength ? value : value[..maximumLength];
        }
    }

    /// <summary>
    /// Kanalın hata/blokaj/yeniden eşitleme koşulundaki değişimlerin izi.
    /// Kutu + kanal başına <see cref="BranchBoxChannelHealthConsts.MaxHistoryPerChannel"/> kayıtla
    /// sınırlıdır: bu bir denetim günlüğü değil, "bu kanal son zamanlarda ne yaşadı" cevabıdır.
    /// </summary>
    public class BranchBoxChannelHealthHistory : BasicAggregateRoot<Guid>, IMultiTenant, IMultiOrganizationUnit
    {
        public Guid? TenantId { get; set; }

        public Guid OrganizationUnitId { get; set; }

        public Guid BranchBoxId { get; private set; }

        public BranchBoxChannel Channel { get; private set; }

        /// <summary>Bulut saati.</summary>
        public DateTime OccurredAt { get; private set; }

        public string? PreviousErrorCode { get; private set; }

        public string? ErrorCode { get; private set; }

        public string? ErrorSummary { get; private set; }

        public string? CorrelationId { get; private set; }

        public int DeadLetterCount { get; private set; }

        public bool FullResyncRequired { get; private set; }

        protected BranchBoxChannelHealthHistory()
        {
        }

        public BranchBoxChannelHealthHistory(
            Guid id,
            BranchBoxChannelHealth health,
            string? previousErrorCode,
            DateTime occurredAt) : base(id)
        {
            TenantId = health.TenantId;
            OrganizationUnitId = health.OrganizationUnitId;
            BranchBoxId = health.BranchBoxId;
            Channel = health.Channel;
            OccurredAt = occurredAt;
            PreviousErrorCode = previousErrorCode;
            ErrorCode = health.ErrorCode;
            ErrorSummary = health.ErrorSummary;
            CorrelationId = health.CorrelationId;
            DeadLetterCount = health.DeadLetterCount;
            FullResyncRequired = health.FullResyncRequired;
        }
    }
}
