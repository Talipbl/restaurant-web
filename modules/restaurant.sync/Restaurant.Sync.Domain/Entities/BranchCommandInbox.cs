using Restaurant.Shared.Organizations;
using Restaurant.Sync.BranchCommands;
using System;
using Volo.Abp;
using Volo.Abp.Domain.Entities.Auditing;
using Volo.Abp.MultiTenancy;

namespace Restaurant.Sync.Entities;

/// <summary>Kutuda komut uygulamasıyla aynı transaction'da tutulan kalıcı teslim kaydı.</summary>
public class BranchCommandInbox : FullAuditedAggregateRoot<Guid>, IMultiTenant, IMultiOrganizationUnit
{
    public Guid? TenantId { get; set; }
    public Guid OrganizationUnitId { get; set; }
    public Guid BoxId { get; private set; }
    public Guid CommandId { get; private set; }
    public long Sequence { get; private set; }
    public string EnvelopeHash { get; private set; } = null!;
    public BranchCommandOutcome Outcome { get; private set; }
    public int AttemptCount { get; private set; }
    public DateTime FirstReceivedAt { get; private set; }
    public DateTime? LastAttemptAt { get; private set; }
    public DateTime? CompletedAt { get; private set; }
    public DateTime? NextAttemptAt { get; private set; }
    public string? ErrorCode { get; private set; }
    public string? ErrorSummary { get; private set; }
    public Guid? ReplayCommandId { get; private set; }

    protected BranchCommandInbox() { }

    public BranchCommandInbox(Guid id, Guid? tenantId, Guid organizationUnitId, Guid boxId,
        Guid commandId, long sequence, string envelopeHash, DateTime receivedAt) : base(id)
    {
        TenantId = tenantId;
        OrganizationUnitId = organizationUnitId;
        BoxId = boxId;
        CommandId = commandId;
        Sequence = sequence;
        EnvelopeHash = Check.NotNullOrWhiteSpace(envelopeHash, nameof(envelopeHash), BranchCommandConsts.MaxHashLength);
        Outcome = BranchCommandOutcome.Executing;
        FirstReceivedAt = receivedAt;
    }

    public void Complete(DateTime now, Guid? replayCommandId)
    {
        AttemptCount++;
        LastAttemptAt = now;
        CompletedAt = now;
        ReplayCommandId = replayCommandId;
        Outcome = BranchCommandOutcome.AwaitingReplay;
        ErrorCode = null;
        ErrorSummary = null;
        NextAttemptAt = null;
    }

    public void BeginRetry(DateTime now)
    {
        if (Outcome != BranchCommandOutcome.RetryableFailure ||
            NextAttemptAt.HasValue && NextAttemptAt > now)
            throw new BusinessException(SyncErrorCodes.BranchCommandNotDeliverable);
        Outcome = BranchCommandOutcome.Executing;
        LastAttemptAt = now;
        ErrorCode = null;
        ErrorSummary = null;
        NextAttemptAt = null;
    }

    public void Fail(BranchCommandOutcome outcome, DateTime now, string errorCode,
        string? errorSummary, DateTime? nextAttemptAt = null)
    {
        if (outcome is not (BranchCommandOutcome.RetryableFailure or BranchCommandOutcome.Rejected or BranchCommandOutcome.ManualIntervention))
            throw new ArgumentOutOfRangeException(nameof(outcome));
        AttemptCount++;
        LastAttemptAt = now;
        Outcome = outcome;
        ErrorCode = Check.NotNullOrWhiteSpace(errorCode, nameof(errorCode), BranchCommandConsts.MaxErrorCodeLength);
        ErrorSummary = string.IsNullOrWhiteSpace(errorSummary) ? null : errorSummary.Length <= BranchCommandConsts.MaxErrorSummaryLength
            ? errorSummary : errorSummary[..BranchCommandConsts.MaxErrorSummaryLength];
        NextAttemptAt = nextAttemptAt;
        if (outcome != BranchCommandOutcome.RetryableFailure)
            CompletedAt = now;
    }
}
