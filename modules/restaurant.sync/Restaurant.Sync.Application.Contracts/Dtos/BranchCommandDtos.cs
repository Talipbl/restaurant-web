using Restaurant.Sync.BranchCommands;
using System;
using System.ComponentModel.DataAnnotations;
using Volo.Abp.Application.Dtos;
using Volo.Abp.Auditing;
using System.Collections.Generic;
using System.Text.Json;

namespace Restaurant.Sync.Dtos;

public class EnqueueBranchCommandDto
{
    public Guid OrganizationUnitId { get; set; }

    [Required, StringLength(BranchCommandConsts.MaxCommandNameLength)]
    public string CommandName { get; set; } = string.Empty;

    [Required, DisableAuditing]
    public string PayloadJson { get; set; } = string.Empty;

    [Required, StringLength(BranchCommandConsts.MaxIdempotencyKeyLength)]
    public string IdempotencyKey { get; set; } = string.Empty;

    public Guid? AggregateId { get; set; }
    public string? ExpectedVersion { get; set; }
    public DateTime? ExpiresAt { get; set; }
    public Guid? CorrelationId { get; set; }
}

public class BranchCommandInvocationDto
{
    public Dictionary<string, JsonElement> Arguments { get; set; } = new(StringComparer.Ordinal);
}

public class BranchCommandDto : EntityDto<Guid>
{
    public Guid OrganizationUnitId { get; set; }
    public Guid BoxId { get; set; }
    public long Sequence { get; set; }
    public string CommandName { get; set; } = string.Empty;
    public string IdempotencyKey { get; set; } = string.Empty;
    public Guid CorrelationId { get; set; }
    public Guid? AggregateId { get; set; }
    public BranchCommandStatus Status { get; set; }
    public int DeliveryCount { get; set; }
    public DateTime AvailableAt { get; set; }
    public DateTime? ExpiresAt { get; set; }
    public DateTime? LastAttemptAt { get; set; }
    public DateTime? CompletedAt { get; set; }
    public string? LastErrorCode { get; set; }
    public string? LastErrorSummary { get; set; }
    public Guid? ReplayCommandId { get; set; }
}

public class PullBranchCommandDto
{
    public Guid BoxId { get; set; }
    [Required, DisableAuditing]
    public string Credential { get; set; } = string.Empty;
    public int ProtocolVersion { get; set; } = BranchCommandConsts.ProtocolVersion;
}

public class BranchCommandEnvelopeDto
{
    public bool Accepted { get; set; }
    public bool IsRevoked { get; set; }
    public int ProtocolVersion { get; set; } = BranchCommandConsts.ProtocolVersion;
    public Guid? CommandId { get; set; }
    public Guid? TenantId { get; set; }
    public Guid OrganizationUnitId { get; set; }
    public Guid BoxId { get; set; }
    public long Sequence { get; set; }
    public string CommandName { get; set; } = string.Empty;
    public int PayloadVersion { get; set; }
    [DisableAuditing]
    public string PayloadJson { get; set; } = string.Empty;
    public string PayloadHash { get; set; } = string.Empty;
    public Guid CorrelationId { get; set; }
    public Guid? ActorUserId { get; set; }
    public Guid? AggregateId { get; set; }
    public string? ExpectedVersion { get; set; }
    public DateTime? ExpiresAt { get; set; }
}

public class ReportBranchCommandOutcomeDto
{
    public Guid BoxId { get; set; }
    [Required, DisableAuditing]
    public string Credential { get; set; } = string.Empty;
    public Guid CommandId { get; set; }
    public BranchCommandOutcome Outcome { get; set; }
    public string? ErrorCode { get; set; }
    public string? ErrorSummary { get; set; }
    public DateTime? NextAttemptAt { get; set; }
    public Guid? ReplayCommandId { get; set; }
}
