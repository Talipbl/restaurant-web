using Restaurant.Shared.Organizations;
using System;
using Volo.Abp;
using Volo.Abp.Domain.Entities.Auditing;
using Volo.Abp.MultiTenancy;

namespace Restaurant.Sync.Entities;

/// <summary>
/// Şubede gerçekleşmiş bir satış mutasyonunun bulutta aynı uygulama servisi yolundan yeniden
/// çalıştırılacak niyet kaydıdır. Kayıt domain değişikliğiyle aynı Unit of Work içinde yazılır.
/// </summary>
public class SyncCommand : FullAuditedAggregateRoot<Guid>, IMultiTenant, IMultiOrganizationUnit
{
    public Guid? TenantId { get; set; }

    public Guid OrganizationUnitId { get; set; }

    /// <summary>Şube başına monoton teslim sırası. Boşluk olabilir; yeniden sıralama yapılamaz.</summary>
    public long Seq { get; private set; }

    public string AggregateType { get; private set; } = null!;

    public Guid AggregateId { get; private set; }

    public string CommandName { get; private set; } = null!;

    public int PayloadVersion { get; private set; }

    public string PayloadJson { get; private set; } = null!;

    public DateTime OccurredAt { get; private set; }

    public DateTime? CatalogVersion { get; private set; }

    public Guid? ActorUserId { get; private set; }

    public Guid? TerminalId { get; private set; }

    /// <summary>Bu replay kaydını üreten bulut→kutu komutu; yerel işlemlerde null.</summary>
    public Guid? CausationCommandId { get; private set; }

    public SyncCommandStatus Status { get; private set; }

    public int RetryCount { get; private set; }

    public DateTime? NextAttemptAt { get; private set; }

    public DateTime? LeaseExpiresAt { get; private set; }

    public string? LeaseOwner { get; private set; }

    public DateTime? LastAttemptAt { get; private set; }

    public DateTime? CompletedAt { get; private set; }

    public string? LastError { get; private set; }

    protected SyncCommand() { }

    public SyncCommand(
        Guid id,
        Guid organizationUnitId,
        long seq,
        string aggregateType,
        Guid aggregateId,
        string commandName,
        int payloadVersion,
        string payloadJson,
        DateTime occurredAt,
        DateTime? catalogVersion,
        Guid? actorUserId,
        Guid? terminalId) : base(id)
    {
        if (seq <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(seq));
        }

        if (payloadVersion <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(payloadVersion));
        }

        OrganizationUnitId = organizationUnitId;
        Seq = seq;
        AggregateType = Check.NotNullOrWhiteSpace(aggregateType, nameof(aggregateType), SyncCommandConsts.MaxAggregateTypeLength);
        AggregateId = aggregateId;
        CommandName = Check.NotNullOrWhiteSpace(commandName, nameof(commandName), SyncCommandConsts.MaxCommandNameLength);
        PayloadVersion = payloadVersion;
        PayloadJson = Check.NotNullOrWhiteSpace(payloadJson, nameof(payloadJson));
        OccurredAt = occurredAt;
        CatalogVersion = catalogVersion;
        ActorUserId = actorUserId;
        TerminalId = terminalId;
        Status = SyncCommandStatus.Pending;
        NextAttemptAt = occurredAt;
    }

    public bool IsClaimable(DateTime now) =>
        Status is SyncCommandStatus.Pending or SyncCommandStatus.Failed ||
        Status == SyncCommandStatus.Sending && LeaseExpiresAt.HasValue && LeaseExpiresAt <= now;

    public void SetCausation(Guid commandId)
    {
        if (commandId == Guid.Empty)
            throw new ArgumentException("Causation command id boş olamaz.", nameof(commandId));
        CausationCommandId = commandId;
    }

    public void Claim(string leaseOwner, DateTime now, TimeSpan leaseDuration)
    {
        if (!IsClaimable(now) || (NextAttemptAt.HasValue && NextAttemptAt > now))
        {
            throw new BusinessException(SyncErrorCodes.CommandNotClaimable)
                .WithData("CommandId", Id)
                .WithData("Status", Status.ToString());
        }

        Status = SyncCommandStatus.Sending;
        LeaseOwner = Check.NotNullOrWhiteSpace(leaseOwner, nameof(leaseOwner), SyncCommandConsts.MaxLeaseOwnerLength);
        LeaseExpiresAt = now.Add(leaseDuration);
        LastAttemptAt = now;
        NextAttemptAt = null;
        RetryCount++;
    }

    public void Complete(DateTime now)
    {
        EnsureSending();
        Status = SyncCommandStatus.Sent;
        CompletedAt = now;
        LeaseOwner = null;
        LeaseExpiresAt = null;
        LastError = null;
    }

    public void FailTransient(
        string? error,
        DateTime now,
        int maxAttempts,
        TimeSpan baseBackoff,
        TimeSpan maxBackoff)
    {
        EnsureSending();
        LastError = Truncate(error);
        LeaseOwner = null;
        LeaseExpiresAt = null;

        if (RetryCount >= maxAttempts)
        {
            Status = SyncCommandStatus.DeadLettered;
            CompletedAt = now;
            return;
        }

        Status = SyncCommandStatus.Failed;
        NextAttemptAt = now.Add(CalculateBackoff(baseBackoff, maxBackoff, RetryCount));
    }

    public void FailPermanent(string? error, DateTime now)
    {
        EnsureSending();
        Status = SyncCommandStatus.DeadLettered;
        LastError = Truncate(error);
        CompletedAt = now;
        LeaseOwner = null;
        LeaseExpiresAt = null;
        NextAttemptAt = null;
    }

    /// <summary>
    /// Dead-letter'daki komutu yeniden gönderime alır. Payload ve sıra değişmez; bulut aynı inbox
    /// satırı üzerinde yeniden dener (reddin nedeni — ör. kapanmamış önceki gün — giderildiyse uygulanır).
    /// </summary>
    public void Requeue()
    {
        if (Status != SyncCommandStatus.DeadLettered)
        {
            throw new BusinessException(SyncErrorCodes.CommandNotClaimable)
                .WithData("CommandId", Id)
                .WithData("Status", Status.ToString());
        }

        Status = SyncCommandStatus.Pending;
        RetryCount = 0;
        NextAttemptAt = null;
        CompletedAt = null;
        LastError = null;
    }

    private void EnsureSending()
    {
        if (Status != SyncCommandStatus.Sending)
        {
            throw new BusinessException(SyncErrorCodes.CommandLeaseLost)
                .WithData("CommandId", Id)
                .WithData("Status", Status.ToString());
        }
    }

    private static TimeSpan CalculateBackoff(
        TimeSpan baseBackoff,
        TimeSpan maxBackoff,
        int attemptCount)
    {
        var multiplier = 1 << Math.Min(Math.Max(attemptCount - 1, 0), 8);
        var ticks = Math.Min(baseBackoff.Ticks * multiplier, maxBackoff.Ticks);
        return TimeSpan.FromTicks(ticks);
    }

    private static string? Truncate(string? error)
    {
        if (error.IsNullOrWhiteSpace())
        {
            return null;
        }

        return error!.Length <= SyncCommandConsts.MaxLastErrorLength
            ? error
            : error[..SyncCommandConsts.MaxLastErrorLength];
    }
}

public static class SyncCommandConsts
{
    public const int MaxAggregateTypeLength = 64;
    public const int MaxCommandNameLength = 128;
    public const int MaxLeaseOwnerLength = 64;
    public const int MaxLastErrorLength = 2048;
}
