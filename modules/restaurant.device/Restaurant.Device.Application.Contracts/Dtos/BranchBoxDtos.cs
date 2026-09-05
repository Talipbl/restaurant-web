using Restaurant.Devices.Enums;
using System;
using System.ComponentModel.DataAnnotations;
using Volo.Abp.Application.Dtos;
using Volo.Abp.Auditing;

namespace Restaurant.Devices.Dtos
{
    /// <summary>bkz. REST-281 - kutunun bulut kaydı ve son bilinen sağlığı.</summary>
    public class BranchBoxDto : EntityDto<Guid>
    {
        public Guid OrganizationUnitId { get; set; }

        public string? OrganizationUnitName { get; set; }

        public string Name { get; set; }

        public BranchBoxStatus Status { get; set; }

        /// <summary>
        /// Kutunun son heartbeat'i eşiği aştıysa false. **Çevrimdışı olmak bozuk olmak değildir** —
        /// internet kesikken kutu satışa devam eder (bkz. ADR.md).
        /// </summary>
        public bool IsOnline { get; set; }

        public DateTime? LastSeenAt { get; set; }

        public string? ReportedVersion { get; set; }

        public string? OperatingSystem { get; set; }

        /// <summary>Kutu içi cihaz komut kuyruğunun derinliği; birikme sağlık göstergesidir.</summary>
        public int LastQueueDepth { get; set; }

        public int LastTerminalCount { get; set; }

        public string? LastErrorSummary { get; set; }

        public DateTime? RevokedAt { get; set; }

        public string? RevokeReason { get; set; }
    }

    public class CreateBranchBoxDto
    {
        [Required]
        public Guid OrganizationUnitId { get; set; }

        [Required]
        [StringLength(128)]
        public string Name { get; set; }
    }

    public class UpdateBranchBoxDto
    {
        [Required]
        [StringLength(128)]
        public string Name { get; set; }
    }

    public class RevokeBranchBoxDto
    {
        /// <summary>İptal gerekçesi zorunludur: kutunun neden kesildiği denetim kaydında kalmalı.</summary>
        [Required]
        [StringLength(512)]
        public string Reason { get; set; }
    }

    /// <summary>
    /// Üretilen sır. Düz metin **yalnızca burada, bir kez** döner; sonra yalnızca hash'i saklandığı
    /// için bir daha okunamaz.
    /// </summary>
    public class BranchBoxSecretDto
    {
        public Guid BoxId { get; set; }

        [DisableAuditing]
        public string Secret { get; set; }

        public DateTime? ExpiresAt { get; set; }
    }

    /* ========================================
     * KUTUNUN ÇAĞIRDIĞI UÇ NOKTALAR
     * ======================================== */

    public class EnrollBranchBoxDto
    {
        [Required]
        public Guid BoxId { get; set; }

        [Required]
        [DisableAuditing]
        public string EnrollmentToken { get; set; }
    }

    /// <summary>
    /// Kutunun sağlık bildirimi. Heartbeat **komut taşımaz**: kuyruk kutudadır ve buluttan
    /// çekilmez (bkz. ADR.md). Buraya gelen yalnızca durumdur.
    /// </summary>
    public class BranchBoxHeartbeatDto
    {
        [Required]
        public Guid BoxId { get; set; }

        /// <summary>Kutunun kimlik sırrı; kullanıcı oturumu yoktur, kutu kendini bununla tanıtır.</summary>
        [Required]
        [DisableAuditing]
        public string Credential { get; set; }

        [StringLength(32)]
        public string? Version { get; set; }

        [StringLength(128)]
        public string? OperatingSystem { get; set; }

        public int QueueDepth { get; set; }

        public int TerminalCount { get; set; }

        [StringLength(1024)]
        public string? LastErrorSummary { get; set; }
    }

    /// <summary>
    /// Heartbeat cevabı. Kutu buradan iki şey öğrenir: hâlâ tanınıyor mu ve sürümü kabul ediliyor
    /// mu. <see cref="IsRevoked"/> true ise kutu açık vardiyayı tamamlar, sonra yeniden açılmaz.
    /// </summary>
    public class BranchBoxHeartbeatResultDto
    {
        public bool Accepted { get; set; }

        /// <summary>Kutu iptal edilmiş. "Buluta ulaşamıyorum" ile KARIŞTIRILMAMALIDIR.</summary>
        public bool IsRevoked { get; set; }

        public DateTime ServerTime { get; set; }
    }
}
