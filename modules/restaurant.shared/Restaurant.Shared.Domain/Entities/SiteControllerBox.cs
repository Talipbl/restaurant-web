using Restaurant.Shared.Enums;
using Restaurant.Shared.Organizations;
using System;
using Volo.Abp;
using Volo.Abp.Domain.Entities.Auditing;
using Volo.Abp.MultiTenancy;

namespace Restaurant.Shared.Entities
{
    /// <summary>
    /// bkz. REST-281 - bir şubede çalışan kutunun (Site Controller) bulut tarafındaki kaydı.
    ///
    /// Sınıf adı bilerek <c>SiteControllerBox</c>'tır, <c>SiteController</c> değil: kutu host'unun
    /// kök ad alanı <c>Restaurant.SiteController</c> olduğu için aynı adlı bir tip, kutunun kendi
    /// kodunda sürekli ad çakışması üretirdi.
    ///
    /// Kimlik doğrulama sırrı BURADA DÜZ METİN TUTULMAZ; yalnızca hash'i saklanır
    /// (<see cref="CredentialHash"/>) — <c>UserPin.PinHash</c> ile aynı gerekçe. Sır yalnızca
    /// enrollment ve rotasyon anında bir kez döner, sonra bir daha okunamaz.
    /// </summary>
    public class SiteControllerBox : FullAuditedAggregateRoot<Guid>, IMultiTenant, IMultiOrganizationUnit
    {
        public Guid? TenantId { get; set; }

        /// <summary>Kutunun hizmet verdiği şube. Bir kutu tek şubeye aittir (bkz. ADR.md).</summary>
        public Guid OrganizationUnitId { get; set; }

        public string Name { get; private set; }

        public SiteControllerBoxStatus Status { get; private set; }

        /// <summary>Kimlik doğrulama sırrının hash'i. Enrollment tamamlanana kadar null.</summary>
        public string? CredentialHash { get; private set; }

        public DateTime? CredentialSetAt { get; private set; }

        /* ========================================
         * HEARTBEAT ile bildirilen alanlar
         * ======================================== */

        /// <summary>Kutunun çalışan sürümü; asgari desteklenen sürüm kontrolü buna bakar (bkz. REST-309).</summary>
        public string? ReportedVersion { get; private set; }

        public string? OperatingSystem { get; private set; }

        public DateTime? LastSeenAt { get; private set; }

        /// <summary>Kutu içi cihaz komut kuyruğunun derinliği; birikme sağlık göstergesidir.</summary>
        public int LastQueueDepth { get; private set; }

        public int LastTerminalCount { get; private set; }

        public string? LastErrorSummary { get; private set; }

        public DateTime? RevokedAt { get; private set; }

        public string? RevokeReason { get; private set; }

        protected SiteControllerBox() { }

        public SiteControllerBox(Guid id, Guid organizationUnitId, string name) : base(id)
        {
            OrganizationUnitId = organizationUnitId;
            SetName(name);
            Status = SiteControllerBoxStatus.Pending;
        }

        public void SetName(string name)
        {
            Name = Check.NotNullOrWhiteSpace(name, nameof(name), SiteControllerConsts.MaxNameLength);
        }

        /// <summary>
        /// Enrollment tamamlandığında çağrılır: kutu kimlik sırrını alır ve bağlanabilir hâle gelir.
        /// İptal edilmiş bir kutu yeniden provizyonlanamaz — yeni kutu yeni kayıt açar; aksi hâlde
        /// çalınmış bir kutunun kaydı sessizce diriltilebilirdi.
        /// </summary>
        public void CompleteEnrollment(string credentialHash, DateTime now)
        {
            if (Status == SiteControllerBoxStatus.Revoked)
            {
                throw new BusinessException(SharedErrorCodes.SiteControllerBoxRevoked)
                    .WithData("BoxId", Id);
            }

            CredentialHash = Check.NotNullOrWhiteSpace(credentialHash, nameof(credentialHash));
            CredentialSetAt = now;
            Status = SiteControllerBoxStatus.Active;
        }

        /// <summary>Sır rotasyonu. Eski sır anında geçersizleşir.</summary>
        public void RotateCredential(string credentialHash, DateTime now)
        {
            EnsureActive();

            CredentialHash = Check.NotNullOrWhiteSpace(credentialHash, nameof(credentialHash));
            CredentialSetAt = now;
        }

        /// <summary>
        /// Kimliği iptal eder. Sır de silinir: iptal edilmiş bir kaydın hâlâ doğrulanabilir bir
        /// sırrı tutması, iptalin yarım kalması demektir.
        /// </summary>
        public void Revoke(string reason, DateTime now)
        {
            if (Status == SiteControllerBoxStatus.Revoked)
            {
                return;
            }

            Status = SiteControllerBoxStatus.Revoked;
            RevokedAt = now;
            RevokeReason = Check.NotNullOrWhiteSpace(reason, nameof(reason), SiteControllerConsts.MaxReasonLength);
            CredentialHash = null;
            CredentialSetAt = null;
        }

        public void RecordHeartbeat(
            DateTime now,
            string? version,
            string? operatingSystem,
            int queueDepth,
            int terminalCount,
            string? lastErrorSummary)
        {
            EnsureActive();

            LastSeenAt = now;
            ReportedVersion = version;
            OperatingSystem = operatingSystem;
            LastQueueDepth = queueDepth;
            LastTerminalCount = terminalCount;
            LastErrorSummary = lastErrorSummary;
        }

        /// <summary>
        /// Kutu "çevrimiçi" mi. Heartbeat'in kesilmesi kutunun BOZUK olduğu anlamına gelmez —
        /// internet kesikken kutu satışa devam eder ve merkezde yalnızca Offline görünür
        /// (bkz. ADR.md → "İnternet yok" ile "kutuya ulaşılamıyor" ayrımı).
        /// </summary>
        public bool IsOnline(DateTime now, TimeSpan threshold)
        {
            return LastSeenAt.HasValue && now - LastSeenAt.Value <= threshold;
        }

        private void EnsureActive()
        {
            if (Status != SiteControllerBoxStatus.Active)
            {
                throw new BusinessException(SharedErrorCodes.SiteControllerBoxNotActive)
                    .WithData("BoxId", Id)
                    .WithData("Status", Status.ToString());
            }
        }
    }

    public static class SiteControllerConsts
    {
        public const int MaxNameLength = 128;

        public const int MaxReasonLength = 512;

        public const int MaxVersionLength = 32;

        public const int MaxOperatingSystemLength = 128;

        public const int MaxErrorSummaryLength = 1024;

        public const int MaxDriverKeyLength = 64;

        public const int MaxConnectionInfoLength = 512;

        /// <summary>Bu süre boyunca heartbeat gelmezse kutu merkezde Offline görünür.</summary>
        public static readonly TimeSpan DefaultOfflineThreshold = TimeSpan.FromMinutes(3);
    }
}
