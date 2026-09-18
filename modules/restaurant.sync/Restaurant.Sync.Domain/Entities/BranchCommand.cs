using Restaurant.Shared.Organizations;
using Restaurant.Sync.BranchCommands;
using System;
using Volo.Abp;
using Volo.Abp.Domain.Entities.Auditing;
using Volo.Abp.MultiTenancy;

namespace Restaurant.Sync.Entities;

/// <summary>Bulutta kalıcı tutulan, belirli bir BranchBox tarafından çekilecek komut.</summary>
public class BranchCommand : FullAuditedAggregateRoot<Guid>, IMultiTenant, IMultiOrganizationUnit
{
    public Guid? TenantId { get; set; }
    public Guid OrganizationUnitId { get; set; }
    public Guid BoxId { get; private set; }
    public long Sequence { get; private set; }
    public string CommandName { get; private set; } = null!;
    public int PayloadVersion { get; private set; }
    public string PayloadJson { get; private set; } = null!;
    public string PayloadHash { get; private set; } = null!;
    public string IdempotencyKey { get; private set; } = null!;
    public Guid CorrelationId { get; private set; }
    public Guid? ActorUserId { get; private set; }
    public Guid? AggregateId { get; private set; }
    public string? ExpectedVersion { get; private set; }
    public DateTime AvailableAt { get; private set; }
    public DateTime? ExpiresAt { get; private set; }
    public BranchCommandStatus Status { get; private set; }
    public int DeliveryCount { get; private set; }
    public DateTime? LastDeliveredAt { get; private set; }
    public DateTime? LastAttemptAt { get; private set; }
    public DateTime? CompletedAt { get; private set; }
    public DateTime? NextAttemptAt { get; private set; }
    public string? LastErrorCode { get; private set; }
    public string? LastErrorSummary { get; private set; }
    public Guid? ReplayCommandId { get; private set; }

    protected BranchCommand() { }

    public BranchCommand(Guid id, Guid organizationUnitId, Guid boxId, long sequence,
        string commandName, int payloadVersion, string payloadJson, string payloadHash,
        string idempotencyKey, Guid correlationId, Guid? actorUserId, Guid? aggregateId,
        string? expectedVersion, DateTime availableAt, DateTime? expiresAt) : base(id)
    {
        if (organizationUnitId == Guid.Empty || boxId == Guid.Empty || sequence <= 0 || payloadVersion <= 0)
            throw new ArgumentException("Komut kapsamı, sırası ve sürümü geçerli olmalıdır.");
        if (expiresAt.HasValue && expiresAt <= availableAt)
            throw new ArgumentException("Komut son kullanma zamanı erişilebilirlik zamanından sonra olmalıdır.");

        OrganizationUnitId = organizationUnitId;
        BoxId = boxId;
        Sequence = sequence;
        CommandName = Check.NotNullOrWhiteSpace(commandName, nameof(commandName), BranchCommandConsts.MaxCommandNameLength);
        PayloadVersion = payloadVersion;
        PayloadJson = Check.NotNullOrWhiteSpace(payloadJson, nameof(payloadJson), BranchCommandConsts.MaxPayloadLength);
        PayloadHash = Check.NotNullOrWhiteSpace(payloadHash, nameof(payloadHash), BranchCommandConsts.MaxHashLength);
        IdempotencyKey = Check.NotNullOrWhiteSpace(idempotencyKey, nameof(idempotencyKey), BranchCommandConsts.MaxIdempotencyKeyLength);
        CorrelationId = correlationId == Guid.Empty ? id : correlationId;
        ActorUserId = actorUserId;
        AggregateId = aggregateId;
        ExpectedVersion = expectedVersion;
        AvailableAt = availableAt;
        ExpiresAt = expiresAt;
        Status = BranchCommandStatus.Queued;
    }

    public bool IsDeliverable(DateTime now) =>
        Status is BranchCommandStatus.Queued or BranchCommandStatus.RetryScheduled or BranchCommandStatus.Delivered
        && AvailableAt <= now && (!NextAttemptAt.HasValue || NextAttemptAt <= now)
        && (!ExpiresAt.HasValue || ExpiresAt > now);

    public void MarkDelivered(DateTime now)
    {
        if (!IsDeliverable(now))
            throw new BusinessException(SyncErrorCodes.BranchCommandNotDeliverable);
        Status = BranchCommandStatus.Delivered;
        DeliveryCount++;
        LastDeliveredAt = now;
    }

    public void ApplyOutcome(BranchCommandOutcome outcome, DateTime now, string? errorCode,
        string? errorSummary, DateTime? nextAttemptAt, Guid? replayCommandId)
    {
        if (outcome == BranchCommandOutcome.Completed)
        {
            // Replay, kutunun ayrı sonuç bildirimiyle yarışabilir; causation kimlikli replay
            // teslim edilmiş komut için tek başına başarı kanıtıdır.
            if (Status is not (BranchCommandStatus.Delivered or BranchCommandStatus.Executing or BranchCommandStatus.AwaitingReplay))
                throw new BusinessException(SyncErrorCodes.BranchCommandNotDeliverable);
        }
        else if (Status is not (BranchCommandStatus.Delivered or BranchCommandStatus.Executing or BranchCommandStatus.RetryScheduled))
        {
            throw new BusinessException(SyncErrorCodes.BranchCommandNotDeliverable);
        }

        LastAttemptAt = now;
        LastErrorCode = Truncate(errorCode, BranchCommandConsts.MaxErrorCodeLength);
        LastErrorSummary = Truncate(errorSummary, BranchCommandConsts.MaxErrorSummaryLength);
        NextAttemptAt = nextAttemptAt;
        ReplayCommandId = replayCommandId ?? ReplayCommandId;
        Status = outcome switch
        {
            BranchCommandOutcome.Executing => BranchCommandStatus.Executing,
            BranchCommandOutcome.AwaitingReplay => BranchCommandStatus.AwaitingReplay,
            BranchCommandOutcome.Completed => BranchCommandStatus.Completed,
            BranchCommandOutcome.RetryableFailure => BranchCommandStatus.RetryScheduled,
            BranchCommandOutcome.Rejected => BranchCommandStatus.Rejected,
            BranchCommandOutcome.ManualIntervention => BranchCommandStatus.ManualIntervention,
            _ => throw new ArgumentOutOfRangeException(nameof(outcome))
        };
        if (Status is BranchCommandStatus.Completed or BranchCommandStatus.Rejected or BranchCommandStatus.ManualIntervention)
            CompletedAt = now;
    }

    public void Cancel(DateTime now)
    {
        if (Status is not (BranchCommandStatus.Queued or BranchCommandStatus.RetryScheduled))
            throw new BusinessException(SyncErrorCodes.BranchCommandCannotBeCancelled);
        Status = BranchCommandStatus.Cancelled;
        CompletedAt = now;
    }

    public void Expire(DateTime now)
    {
        Status = BranchCommandStatus.Expired;
        CompletedAt = now;
    }

    private static string? Truncate(string? value, int maximumLength) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Length <= maximumLength ? value : value[..maximumLength];
}
