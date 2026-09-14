using System;
using Restaurant.Shared.Organizations;
using Restaurant.Sync.ChangeFeed;
using Volo.Abp.Domain.Entities;
using Volo.Abp.MultiTenancy;

namespace Restaurant.Sync.Entities;

/// <summary>Tenant, şube ve kanal başına transaction içinde artırılan kalıcı sayaç.</summary>
public class SyncChangeFeedStream : AggregateRoot<Guid>, IMultiTenant, IMultiOrganizationUnit
{
    public Guid? TenantId { get; set; }
    public Guid OrganizationUnitId { get; set; }
    public SyncChangeFeedChannel Channel { get; private set; }
    public Guid Generation { get; private set; }
    public long LastSequence { get; private set; }
    public long MinRetainedSequence { get; private set; }

    protected SyncChangeFeedStream() { }

    public SyncChangeFeedStream(Guid id, Guid? tenantId, Guid organizationUnitId,
        SyncChangeFeedChannel channel, Guid generation) : base(id)
    {
        TenantId = tenantId;
        OrganizationUnitId = organizationUnitId;
        Channel = channel;
        Generation = generation;
        MinRetainedSequence = 1;
    }

    public long NextSequence() => LastSequence = checked(LastSequence + 1);

    public void AdvanceRetention(long minRetainedSequence)
    {
        if (minRetainedSequence > MinRetainedSequence)
        {
            MinRetainedSequence = minRetainedSequence;
        }
    }
}
