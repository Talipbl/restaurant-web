using System;
using Restaurant.Shared.Organizations;
using Restaurant.Sync.ChangeFeed;
using Volo.Abp.Domain.Entities;
using Volo.Abp.MultiTenancy;

namespace Restaurant.Sync.Entities;

/// <summary>Kutuda projection ve watermark ile aynı transaction'da yazılan teslim makbuzu.</summary>
public class SyncChangeFeedInbox : AggregateRoot<Guid>, IMultiTenant, IMultiOrganizationUnit
{
    public Guid? TenantId { get; set; }
    public Guid OrganizationUnitId { get; set; }
    public SyncChangeFeedChannel Channel { get; private set; }
    public Guid FeedEntryId { get; private set; }
    public long Sequence { get; private set; }
    public DateTime AppliedAt { get; private set; }

    protected SyncChangeFeedInbox() { }

    public SyncChangeFeedInbox(Guid id, Guid? tenantId, Guid organizationUnitId,
        SyncChangeFeedChannel channel, Guid feedEntryId, long sequence, DateTime appliedAt) : base(id)
    {
        TenantId = tenantId;
        OrganizationUnitId = organizationUnitId;
        Channel = channel;
        FeedEntryId = feedEntryId;
        Sequence = sequence;
        AppliedAt = appliedAt;
    }
}
