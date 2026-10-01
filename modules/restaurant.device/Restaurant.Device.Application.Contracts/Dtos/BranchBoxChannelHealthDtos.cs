using Restaurant.Devices.ChannelHealth;
using Restaurant.Devices.Enums;
using System;
using System.Collections.Generic;
using Volo.Abp.Application.Dtos;

namespace Restaurant.Devices.Dtos
{
    /// <summary>
    /// bkz. REST-330 - kanal sağlığı listesi filtresi. Sayfalama KUTU bazındadır: her kutu en
    /// fazla <see cref="BranchBoxChannelHealthConsts.MaxChannelCount"/> kanal taşır, yani sayfa
    /// boyutu cevabın büyüklüğünü sınırlar.
    /// </summary>
    public class GetBranchBoxChannelHealthListDto : PagedResultRequestDto
    {
        public Guid? OrganizationUnitId { get; set; }

        public Guid? BranchBoxId { get; set; }

        public GetBranchBoxChannelHealthListDto()
        {
            MaxResultCount = 20;
        }
    }

    /// <summary>bkz. REST-330 - host yüzeyi kiracıya göre de süzebilir.</summary>
    public class GetHostBranchBoxChannelHealthListDto : GetBranchBoxChannelHealthListDto
    {
        public Guid? TenantId { get; set; }
    }

    public class GetBranchBoxChannelHealthHistoryDto : PagedResultRequestDto
    {
        public BranchBoxChannel? Channel { get; set; }

        public GetBranchBoxChannelHealthHistoryDto()
        {
            MaxResultCount = BranchBoxChannelHealthConsts.MaxHistoryPerChannel;
        }
    }

    /// <summary>
    /// bkz. REST-330 - kanal sağlığı cevabı. <see cref="IsEnabled"/> false ise liste boştur:
    /// görünüm, backfill tamamlanıp kiracıda bayrak açılana kadar kapalıdır.
    /// </summary>
    public class BranchBoxChannelHealthListResultDto : PagedResultDto<BranchBoxHealthSummaryDto>
    {
        public bool IsEnabled { get; set; }
    }

    public class BranchBoxHealthSummaryDto
    {
        public Guid BranchBoxId { get; set; }

        public Guid? TenantId { get; set; }

        public Guid OrganizationUnitId { get; set; }

        public string Name { get; set; } = null!;

        public BranchBoxStatus Status { get; set; }

        public bool IsOnline { get; set; }

        public DateTime? LastSeenAt { get; set; }

        public string? ReportedVersion { get; set; }

        /// <summary>Kutunun en kötü kanalı; liste ekranındaki tek rozet budur.</summary>
        public BranchBoxChannelState WorstState { get; set; }

        public List<BranchBoxChannelHealthDto> Channels { get; set; } = new();
    }

    /// <summary>
    /// Bir kanalın değerlendirilmiş durumu: kutunun bildirdiği olgular + bulutun hesapladığı
    /// hedef ve durum. <see cref="State"/> saklanmaz, her okumada hesaplanır.
    /// </summary>
    public class BranchBoxChannelHealthDto
    {
        public BranchBoxChannel Channel { get; set; }

        public BranchBoxChannelState State { get; set; }

        /// <summary>Kanal bu kiracıda rollout bayrağıyla kapalı; durum bu yüzden <c>Unknown</c>'dır, arıza değildir.</summary>
        public bool IsDisabled { get; set; }

        /// <summary>Tam yeniden eşitleme gerekiyor; <see cref="State"/>'ten AYRI bayraktır, "sağlıklı" ile örtülmez.</summary>
        public bool FullResyncRequired { get; set; }

        public int CapabilityVersion { get; set; }

        public string? TargetVersion { get; set; }

        public long? TargetSequence { get; set; }

        public string? AppliedVersion { get; set; }

        public long? AppliedSequence { get; set; }

        /// <summary>Hedef ile uygulanan arasındaki sıra farkı; hedef bilinmiyorsa null.</summary>
        public long? SequenceLag { get; set; }

        public DateTime? LastAttemptAt { get; set; }

        public DateTime? LastSuccessAt { get; set; }

        public long? AgeSeconds { get; set; }

        public int ConsecutiveFailureCount { get; set; }

        public string? ErrorCode { get; set; }

        public string? ErrorSummary { get; set; }

        public string? CorrelationId { get; set; }

        /// <summary>Etkin hatanın ilk görüldüğü an (bulut saati).</summary>
        public DateTime? ErrorSince { get; set; }

        public int PendingCount { get; set; }

        public long? OldestPendingAgeSeconds { get; set; }

        public int DeadLetterCount { get; set; }

        /// <summary>Bu kanal raporunun buluta ulaştığı an (bulut saati); hiç rapor yoksa null.</summary>
        public DateTime? ReportedAt { get; set; }
    }

    /// <summary>bkz. REST-330 - kanalın durum/hata değişimlerinin sınırlı geçmişi.</summary>
    public class BranchBoxChannelHealthHistoryDto : EntityDto<Guid>
    {
        public Guid BranchBoxId { get; set; }

        public BranchBoxChannel Channel { get; set; }

        public DateTime OccurredAt { get; set; }

        public string? PreviousErrorCode { get; set; }

        public string? ErrorCode { get; set; }

        public string? ErrorSummary { get; set; }

        public string? CorrelationId { get; set; }

        public int DeadLetterCount { get; set; }

        public bool FullResyncRequired { get; set; }
    }
}
