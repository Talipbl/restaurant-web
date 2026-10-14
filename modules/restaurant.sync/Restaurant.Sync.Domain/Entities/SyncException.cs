using System;
using Restaurant.Shared.Organizations;
using Restaurant.Sync.Events;
using Volo.Abp.Domain.Entities;
using Volo.Abp.MultiTenancy;

namespace Restaurant.Sync.Entities;

/// <summary>
/// Senkron hatası ve mutabakat işaretinin çözüm akışının başlangıcı. Bağlı kayıt olay gelen kutusudur
/// (<see cref="EventInboxId"/>); ham içerik bu silinmeyen gelen kutusu kaydındadır.
/// </summary>
public class SyncException : AggregateRoot<Guid>, IMultiTenant, IMultiOrganizationUnit
{
    public const int MaxDetailLength = 1024;

    public Guid? TenantId { get; set; }
    public Guid OrganizationUnitId { get; set; }
    public Guid? EventInboxId { get; private set; }
    public SyncExceptionKind Kind { get; private set; }
    public Guid AggregateId { get; private set; }
    public string ErrorCode { get; private set; } = null!;

    /// <summary>İşaretin ayrıntısı (ör. eksik alanların adları).</summary>
    public string? Detail { get; private set; }
    public DateTime FirstAttemptAt { get; private set; }
    public DateTime LastAttemptAt { get; private set; }
    public int AttemptCount { get; private set; }
    public bool Resolved { get; private set; }

    protected SyncException() { }

    public SyncException(
        Guid id,
        SyncEventInbox inbox,
        Guid aggregateId,
        SyncExceptionKind kind,
        string errorCode,
        string? detail,
        DateTime now) : base(id)
    {
        TenantId = inbox.TenantId;
        OrganizationUnitId = inbox.OrganizationUnitId;
        EventInboxId = inbox.Id;
        Kind = kind;
        AggregateId = aggregateId;
        ErrorCode = errorCode;
        Detail = detail is { Length: > MaxDetailLength } ? detail[..MaxDetailLength] : detail;
        FirstAttemptAt = LastAttemptAt = now;
        AttemptCount = 1;
    }

    public void RecordAttempt(DateTime now)
    {
        LastAttemptAt = now;
        AttemptCount = checked(AttemptCount + 1);
    }

    /// <summary>Aynı olayın yeniden denemesi uygulandı; kayıt iz olarak kalır.</summary>
    public void MarkResolved(DateTime now)
    {
        RecordAttempt(now);
        Resolved = true;
    }
}
