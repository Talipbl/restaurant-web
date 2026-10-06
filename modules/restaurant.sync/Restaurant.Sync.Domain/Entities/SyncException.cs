using System;
using Restaurant.Shared.Organizations;
using Volo.Abp.Domain.Entities;
using Volo.Abp.MultiTenancy;

namespace Restaurant.Sync.Entities;

/// <summary>Senkron hatası çözüm akışının başlangıcı; ham payload, bağlı silinmeyen inbox kaydındadır.</summary>
public class SyncException : AggregateRoot<Guid>, IMultiTenant, IMultiOrganizationUnit
{
    public Guid? TenantId { get; set; }
    public Guid OrganizationUnitId { get; set; }
    public Guid InboxId { get; private set; }
    public Guid AggregateId { get; private set; }
    public string ErrorCode { get; private set; } = null!;
    public DateTime FirstAttemptAt { get; private set; }
    public DateTime LastAttemptAt { get; private set; }
    public int AttemptCount { get; private set; }
    public bool Resolved { get; private set; }

    protected SyncException() { }

    public SyncException(Guid id, SyncCommandInbox inbox) : base(id)
    {
        TenantId = inbox.TenantId;
        OrganizationUnitId = inbox.OrganizationUnitId;
        InboxId = inbox.Id;
        AggregateId = inbox.AggregateId;
        ErrorCode = inbox.ErrorCode!;
        FirstAttemptAt = LastAttemptAt = inbox.LastAttemptAt;
        AttemptCount = 1;
    }

    public void RecordAttempt(DateTime now)
    {
        LastAttemptAt = now;
        AttemptCount = checked(AttemptCount + 1);
    }

    /// <summary>Aynı komutun yeniden denemesi uygulandı; istisna kaydı iz olarak kalır.</summary>
    public void MarkResolved(DateTime now)
    {
        RecordAttempt(now);
        Resolved = true;
    }
}
