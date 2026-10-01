using System;
using Restaurant.Sync.ChangeFeed;
using Volo.Abp.Domain.Entities;
using Volo.Abp.MultiTenancy;

namespace Restaurant.Sync.Entities;

/// <summary>
/// İş mutasyonuyla aynı transaction'da yazılan payload'sız projection sinyali. PIN/PIN hash,
/// credential veya serbest JSON taşımaz; dağıtıcı bu kaydı şube feed'lerine dönüştürür.
/// </summary>
public class SyncChangeOutbox : AggregateRoot<Guid>, IMultiTenant
{
    public Guid? TenantId { get; set; }
    public SyncChangeFeedChannel Channel { get; private set; }
    public string ProjectionKind { get; private set; } = string.Empty;
    public Guid ProjectionId { get; private set; }
    public SyncChangeFeedOperation Operation { get; private set; }
    public DateTime OccurredAt { get; private set; }
    public DateTime? ProcessedAt { get; private set; }
    public DateTime? LeaseExpiresAt { get; private set; }
    public string? LeaseOwner { get; private set; }

    protected SyncChangeOutbox() { }

    public SyncChangeOutbox(Guid id, Guid? tenantId, SyncChangeFeedChannel channel,
        string projectionKind, Guid projectionId, SyncChangeFeedOperation operation,
        DateTime occurredAt) : base(id)
    {
        TenantId = tenantId;
        Channel = channel;
        ProjectionKind = projectionKind;
        ProjectionId = projectionId;
        Operation = operation;
        OccurredAt = occurredAt;
    }

    public void Claim(string owner, DateTime expiresAt)
    {
        LeaseOwner = owner;
        LeaseExpiresAt = expiresAt;
    }

    public void MarkProcessed(DateTime now)
    {
        ProcessedAt = now;
        LeaseOwner = null;
        LeaseExpiresAt = null;
    }
}
