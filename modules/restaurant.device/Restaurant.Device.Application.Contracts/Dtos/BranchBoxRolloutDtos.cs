using Restaurant.Devices.Rollout;
using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using Volo.Abp.Application.Dtos;
using Volo.Abp.Auditing;
using Volo.Abp.Content;

namespace Restaurant.Devices.Dtos
{
    /* ========================================
     * SÜRÜMLER (bkz. REST-331)
     * ======================================== */

    public class BranchBoxReleaseDto : EntityDto<Guid>
    {
        public string Version { get; set; } = null!;

        public string PackageId { get; set; } = null!;

        public string RuntimeIdentifier { get; set; } = null!;

        public string? MinimumCurrentVersion { get; set; }

        public string? MaximumCurrentVersion { get; set; }

        public string TargetSchemaVersion { get; set; } = null!;

        public string PayloadSha256 { get; set; } = null!;

        public string PackageSha256 { get; set; } = null!;

        public long PackageSizeBytes { get; set; }

        public string SigningKeyId { get; set; } = null!;

        public DateTime PublishedAt { get; set; }

        public string? MinimumSyncProtocolVersion { get; set; }

        public BranchBoxReleaseStatus Status { get; set; }

        public bool IsSecurityRequired { get; set; }

        public string? Notes { get; set; }

        public DateTime CreationTime { get; set; }
    }

    /// <summary>
    /// Paket yükleme. Manifest alanları istekte TAŞINMAZ; hepsi imzalı manifestten okunur —
    /// istekte ayrı sürüm alanı olsaydı paketle kayıt ayrışabilirdi.
    /// </summary>
    public class UploadBranchBoxReleaseDto
    {
        [Required]
        public IRemoteStreamContent Package { get; set; } = null!;

        public bool IsSecurityRequired { get; set; }

        [StringLength(BranchBoxRolloutConsts.MaxNotesLength)]
        public string? Notes { get; set; }
    }

    public class SetBranchBoxReleaseSecurityDto
    {
        public bool IsSecurityRequired { get; set; }

        [Required]
        [StringLength(BranchBoxRolloutConsts.MaxReasonLength)]
        public string Reason { get; set; } = null!;
    }

    /// <summary>Gerekçe zorunlu rollout eylemleri (geri çekme, sürdürme, iptal, atama temizleme).</summary>
    public class BranchBoxRolloutReasonDto
    {
        [Required]
        [StringLength(BranchBoxRolloutConsts.MaxReasonLength)]
        public string Reason { get; set; } = null!;
    }

    /// <summary>Duraklatmada gerekçe isteğe bağlıdır: duraklatma geri alınabilir ve eşik aşımı değildir.</summary>
    public class PauseBranchBoxRolloutDto
    {
        [StringLength(BranchBoxRolloutConsts.MaxReasonLength)]
        public string? Reason { get; set; }
    }

    /* ========================================
     * PLANLAR
     * ======================================== */

    public class CreateBranchBoxRolloutPlanDto
    {
        [Required]
        [StringLength(128)]
        public string Name { get; set; } = null!;

        [Required]
        public Guid ReleaseId { get; set; }

        /// <summary>Kapsam; <c>null</c> bütün kiracılar.</summary>
        public Guid? ScopeTenantId { get; set; }

        [Range(1, 100)]
        public int FailureThresholdPercent { get; set; } = BranchBoxRolloutConsts.DefaultFailureThresholdPercent;

        public DateTime? ApplyDeadline { get; set; }
    }

    public class BranchBoxRolloutPlanDto : EntityDto<Guid>
    {
        public string Name { get; set; } = null!;

        public Guid ReleaseId { get; set; }

        public string TargetVersion { get; set; } = null!;

        public Guid? ScopeTenantId { get; set; }

        public BranchBoxRolloutStatus Status { get; set; }

        public BranchBoxRing? CurrentRing { get; set; }

        public int FailureThresholdPercent { get; set; }

        public DateTime? ApplyDeadline { get; set; }

        public DateTime? StartedAt { get; set; }

        public DateTime? FinishedAt { get; set; }

        public DateTime? HaltedAt { get; set; }

        public string? HaltReason { get; set; }

        public DateTime CreationTime { get; set; }

        public BranchBoxRolloutProgressDto Progress { get; set; } = new();
    }

    public class BranchBoxRolloutProgressDto
    {
        public int Assigned { get; set; }

        public int Pending { get; set; }

        public int Applying { get; set; }

        public int Healthy { get; set; }

        public int Failed { get; set; }

        /// <summary>Son halka açılışının dökümü; yalnız o eylemin cevabında dolu.</summary>
        public BranchBoxRolloutMaterializationDto? LastMaterialization { get; set; }
    }

    public class BranchBoxRolloutMaterializationDto
    {
        public int Assigned { get; set; }

        public int AlreadyAssigned { get; set; }

        public int AlreadyCurrent { get; set; }

        public int SkippedDirect { get; set; }

        /// <summary>Sürümü bilinmeyen ya da paket aralığı dışındaki kutular.</summary>
        public int SkippedIncompatible { get; set; }

        /// <summary>bkz. REST-331 Faz 5 - yazılımını kendisi güncelleyemeyen (elle kurulmalı) kutular.</summary>
        public int SkippedNoAgent { get; set; }
    }

    /// <summary>bkz. REST-331 Faz 5 - asgari güvenli sürümün altındaki kutular.</summary>
    public class BranchBoxRolloutComplianceDto
    {
        /// <summary>Asgari güvenli sürüm; güvenlik zorunlu işaretli sürüm yoksa null (politika kapalı).</summary>
        public string? MinimumSafeVersion { get; set; }

        public List<BranchBoxComplianceItemDto> Boxes { get; set; } = new();
    }

    public class BranchBoxComplianceItemDto
    {
        public Guid BranchBoxId { get; set; }

        public Guid? TenantId { get; set; }

        public string Name { get; set; } = null!;

        public string? ReportedVersion { get; set; }

        /// <summary>False ise kutu hedefi çekip kuramaz: elle kurulmalı (kabul kriteri 8).</summary>
        public bool CanSelfUpdate { get; set; }

        public string? TargetVersion { get; set; }

        public BranchBoxDesiredStateSource? TargetSource { get; set; }

        public BranchBoxSoftwareUpdateState? ReportedState { get; set; }

        public string? ReportedErrorCode { get; set; }
    }

    /* ========================================
     * KUTU HEDEFİ
     * ======================================== */

    public class BranchBoxDesiredStateDto
    {
        public Guid BranchBoxId { get; set; }

        public Guid? TenantId { get; set; }

        public Guid OrganizationUnitId { get; set; }

        public long Sequence { get; set; }

        public Guid? ReleaseId { get; set; }

        public string? TargetVersion { get; set; }

        public BranchBoxDesiredStateSource? Source { get; set; }

        public Guid? RolloutPlanId { get; set; }

        public bool IsSecurityRequired { get; set; }

        public DateTime? ApplyDeadline { get; set; }

        public DateTime ChangedAt { get; set; }

        public BranchBoxSoftwareUpdateState? ReportedState { get; set; }

        public string? ReportedErrorCode { get; set; }

        public DateTime? ReportedAt { get; set; }
    }

    public class GetBranchBoxRolloutAssignmentsDto : PagedResultRequestDto
    {
        public GetBranchBoxRolloutAssignmentsDto()
        {
            MaxResultCount = 50;
        }
    }

    public class AssignBranchBoxReleaseDto
    {
        [Required]
        public Guid ReleaseId { get; set; }

        public DateTime? ApplyDeadline { get; set; }

        [Required]
        [StringLength(BranchBoxRolloutConsts.MaxReasonLength)]
        public string Reason { get; set; } = null!;
    }

    public class SetBranchBoxRingDto
    {
        [Required]
        [EnumDataType(typeof(BranchBoxRing))]
        public BranchBoxRing Ring { get; set; }
    }

    public class BranchBoxRolloutAuditLogDto : EntityDto<Guid>
    {
        public BranchBoxRolloutOperation Operation { get; set; }

        public Guid? ReleaseId { get; set; }

        public Guid? RolloutPlanId { get; set; }

        public Guid? BranchBoxId { get; set; }

        public Guid? BoxTenantId { get; set; }

        public string? Reason { get; set; }

        public string? Detail { get; set; }

        public DateTime CreationTime { get; set; }

        /// <summary>Eylemi yapan host kullanıcısı; otomatik durdurmada boş.</summary>
        public Guid? CreatorId { get; set; }
    }

    public class GetBranchBoxRolloutAuditLogsDto : PagedResultRequestDto
    {
        public Guid? RolloutPlanId { get; set; }

        public Guid? ReleaseId { get; set; }

        public Guid? BranchBoxId { get; set; }

        public GetBranchBoxRolloutAuditLogsDto()
        {
            MaxResultCount = 50;
        }
    }
    /* ========================================
     * KUTUNUN ÇAĞIRDIĞI UÇLAR (bkz. REST-331 Faz 2)
     * ======================================== */

    /// <summary>
    /// Kutu hedefini çeker. Kutu kimliği ve kiracı/şube KAYITTAN çözülür; istekte kapsam
    /// taşınmaz — taşınsaydı çalınmış bir sır başka kutunun hedefini okuyabilirdi.
    /// </summary>
    public class BranchBoxDesiredStateRequestDto
    {
        [Required]
        public Guid BoxId { get; set; }

        [Required]
        [DisableAuditing]
        public string Credential { get; set; } = null!;

        public int ProtocolVersion { get; set; }

        /// <summary>Kutunun elindeki son sıra; yalnız teşhis içindir, cevap her zaman tam durumdur.</summary>
        public long? KnownSequence { get; set; }
    }

    public class BranchBoxDesiredStateResponseDto
    {
        public bool Accepted { get; set; }

        public bool IsRevoked { get; set; }

        public int ProtocolVersion { get; set; }

        /// <summary>Kiracıda rollout kapalı; kutu kurulu sürümünde kalır ve uzun aralıkla yoklar.</summary>
        public bool IsEnabled { get; set; }

        public DateTime ServerTime { get; set; }

        /// <summary>Bu cevabın geçerlilik sonu; kutu süresi geçmiş hedefle kuruluma başlamaz.</summary>
        public DateTime ExpiresAt { get; set; }

        public long Sequence { get; set; }

        public bool HasTarget { get; set; }

        public Guid? ReleaseId { get; set; }

        public string? TargetVersion { get; set; }

        /// <summary>ZIP'in tamamının özeti; indirme bunun tutması ve paket imzası doğrulanmadan kullanılmaz.</summary>
        public string? PackageSha256 { get; set; }

        public long PackageSizeBytes { get; set; }

        public string? SigningKeyId { get; set; }

        public bool IsSecurityRequired { get; set; }

        public DateTime? ApplyDeadline { get; set; }

        /// <summary>Bakım penceresi başlangıcı (<c>HH:mm</c>, <see cref="TimeZone"/> saatiyle).</summary>
        public string MaintenanceWindowStart { get; set; } = null!;

        public string MaintenanceWindowEnd { get; set; } = null!;

        /// <summary>Kiracının saat dilimi (ABP <c>Abp.Timing.TimeZone</c>).</summary>
        public string TimeZone { get; set; } = null!;
    }

    public class BranchBoxSoftwareUpdateReportDto
    {
        [Required]
        public Guid BoxId { get; set; }

        [Required]
        [DisableAuditing]
        public string Credential { get; set; } = null!;

        /// <summary>Raporun ait olduğu teslimat; güncel değilse rapor yok sayılır.</summary>
        [Range(1, long.MaxValue)]
        public long Sequence { get; set; }

        [EnumDataType(typeof(BranchBoxSoftwareUpdateState))]
        public BranchBoxSoftwareUpdateState State { get; set; }

        /// <summary>Makinece okunabilir hata KODU; serbest metin taşınmaz.</summary>
        [StringLength(BranchBoxRolloutConsts.MaxErrorCodeLength)]
        public string? ErrorCode { get; set; }
    }

    public class BranchBoxSoftwareUpdateReportResultDto
    {
        public bool Accepted { get; set; }

        public bool IsRevoked { get; set; }

        /// <summary>Rapor güncel teslimata aitti ve kaydedildi; false ise kutu hedefini tazelemeli.</summary>
        public bool Recorded { get; set; }
    }
}
