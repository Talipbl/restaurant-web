using System;
using Restaurant.Shared.Organizations;
using Restaurant.Sync.ChangeFeed;
using Volo.Abp.Domain.Entities;
using Volo.Abp.MultiTenancy;

namespace Restaurant.Sync.Entities;

/// <summary>Bulutta kutunun kalıcı olarak uyguladığını bildirdiği son kanal sırası.</summary>
public class SyncChangeFeedCheckpoint : AggregateRoot<Guid>, IMultiTenant, IMultiOrganizationUnit
{
    public Guid? TenantId { get; set; }
    public Guid OrganizationUnitId { get; set; }
    public Guid BoxId { get; private set; }
    public SyncChangeFeedChannel Channel { get; private set; }
    public Guid Generation { get; private set; }
    public long LastAcknowledgedSequence { get; private set; }
    public DateTime LastAcknowledgedAt { get; private set; }

    protected SyncChangeFeedCheckpoint() { }

    public SyncChangeFeedCheckpoint(Guid id, Guid? tenantId, Guid organizationUnitId, Guid boxId,
        SyncChangeFeedChannel channel, Guid generation, DateTime now) : base(id)
    {
        TenantId = tenantId;
        OrganizationUnitId = organizationUnitId;
        BoxId = boxId;
        Channel = channel;
        Generation = generation;
        LastAcknowledgedAt = now;
    }

    public void Acknowledge(Guid generation, long sequence, DateTime now)
    {
        if (generation != Generation || sequence < LastAcknowledgedSequence)
        {
            return;
        }

        LastAcknowledgedSequence = sequence;
        LastAcknowledgedAt = now;
    }
}
