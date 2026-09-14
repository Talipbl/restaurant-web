using System;
using Restaurant.Shared.Organizations;
using Restaurant.Sync.ChangeFeed;
using Volo.Abp.Domain.Entities;
using Volo.Abp.MultiTenancy;

namespace Restaurant.Sync.Entities;

/// <summary>Bir şubenin tek kanalında sıralı ve tekrar okunabilir teslim kaydı.</summary>
public class SyncChangeFeedEntry : AggregateRoot<Guid>, IMultiTenant, IMultiOrganizationUnit
{
    public Guid? TenantId { get; set; }
    public Guid OrganizationUnitId { get; set; }
    public SyncChangeFeedChannel Channel { get; private set; }
    public long Sequence { get; private set; }
    public Guid OutboxId { get; private set; }
    public string ProjectionKind { get; private set; } = string.Empty;
    public Guid ProjectionId { get; private set; }
    public SyncChangeFeedOperation Operation { get; private set; }
    public DateTime OccurredAt { get; private set; }

    protected SyncChangeFeedEntry() { }

    public SyncChangeFeedEntry(Guid id, Guid? tenantId, Guid organizationUnitId,
        SyncChangeFeedChannel channel, long sequence, Guid outboxId, string projectionKind,
        Guid projectionId, SyncChangeFeedOperation operation, DateTime occurredAt) : base(id)
    {
        TenantId = tenantId;
        OrganizationUnitId = organizationUnitId;
        Channel = channel;
        Sequence = sequence;
        OutboxId = outboxId;
        ProjectionKind = projectionKind;
        ProjectionId = projectionId;
        Operation = operation;
        OccurredAt = occurredAt;
    }
}
