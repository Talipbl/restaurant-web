using System;
using System.ComponentModel.DataAnnotations;
using Volo.Abp.Auditing;

namespace Restaurant.Sync.Dtos;

/// <summary>BranchBox'ın buluta gönderdiği tek, sıralı komut zarfı.</summary>
public class SubmitSyncCommandDto
{
    public Guid CommandId { get; set; }

    [Required, StringLength(64, MinimumLength = 64)]
    public string PayloadHash { get; set; } = string.Empty;

    public Guid BoxId { get; set; }

    [Required]
    [DisableAuditing]
    public string Credential { get; set; } = string.Empty;

    public Guid? TenantId { get; set; }

    public Guid OrganizationUnitId { get; set; }

    [Range(1, long.MaxValue)]
    public long Seq { get; set; }

    [Required, StringLength(64)]
    public string AggregateType { get; set; } = string.Empty;

    public Guid AggregateId { get; set; }

    [Required, StringLength(128)]
    public string CommandName { get; set; } = string.Empty;

    [Range(1, int.MaxValue)]
    public int PayloadVersion { get; set; }

    [Required]
    public string PayloadJson { get; set; } = string.Empty;

    public DateTime OccurredAt { get; set; }

    public DateTime? CatalogVersion { get; set; }

    public Guid? ActorUserId { get; set; }

    public Guid? TerminalId { get; set; }

    public Guid? CausationCommandId { get; set; }
}

/// <summary>REST-299 replay uç noktasının tek komut için kabul sonucu.</summary>
public class SubmitSyncCommandResultDto
{
    public bool Accepted { get; set; }

    public bool IsDuplicate { get; set; }

    public bool IsPermanentFailure { get; set; }

    [StringLength(2048)]
    public string? Error { get; set; }
}
