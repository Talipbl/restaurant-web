using System;
using Restaurant.Shared.Organizations;
using Restaurant.Sync.Events;
using Volo.Abp.Domain.Entities;
using Volo.Abp.MultiTenancy;

namespace Restaurant.Sync.Entities;

/// <summary>
/// Bulutun aldığı bir olayın kaydı. Olay kimliği tekildir: aynı olay ikinci kez gelirse yeniden
/// uygulanmaz. Uygulanamayan (bekletilen) olay da burada durur; kutu aynı olayı yeniden gönderince
/// bu satır güncellenir. Gövde saklanır: projektör hatası düzeltilince olay yeniden yansıtılabilir.
/// </summary>
public class SyncEventInbox : BasicAggregateRoot<Guid>, IMultiTenant, IMultiOrganizationUnit
{
    public const int MaxErrorCodeLength = 256;

    public Guid? TenantId { get; set; }

    public Guid OrganizationUnitId { get; set; }

    public Guid BoxId { get; private set; }

    public Guid EventId { get; private set; }

    public string StreamId { get; private set; } = null!;

    public long StreamSeq { get; private set; }

    public string EventType { get; private set; } = null!;

    public int SchemaVersion { get; private set; }

    public DateTime OccurredAt { get; private set; }

    public string PayloadHash { get; private set; } = null!;

    public string BodyJson { get; private set; } = null!;

    public SyncEventInboxStatus Status { get; private set; }

    public string? ErrorCode { get; private set; }

    public int AttemptCount { get; private set; }

    public DateTime FirstAttemptAt { get; private set; }

    public DateTime LastAttemptAt { get; private set; }

    public DateTime? AppliedAt { get; private set; }

    protected SyncEventInbox() { }

    public SyncEventInbox(
        Guid id,
        Guid? tenantId,
        Guid organizationUnitId,
        Guid boxId,
        SyncEventEnvelope envelope,
        string bodyJson,
        DateTime now) : base(id)
    {
        TenantId = tenantId;
        OrganizationUnitId = organizationUnitId;
        BoxId = boxId;
        EventId = envelope.EventId!.Value;
        StreamId = envelope.StreamId!;
        StreamSeq = envelope.StreamSeq!.Value;
        EventType = envelope.EventType!;
        SchemaVersion = envelope.SchemaVersion!.Value;
        OccurredAt = envelope.OccurredAt!.Value;
        PayloadHash = envelope.PayloadHash!;
        BodyJson = bodyJson;
        Status = SyncEventInboxStatus.Waiting;
        FirstAttemptAt = LastAttemptAt = now;
        AttemptCount = 1;
    }

    /// <summary>Bekleyen olayın kutudan yeniden gelişi.</summary>
    public void RecordAttempt(DateTime now)
    {
        AttemptCount = checked(AttemptCount + 1);
        LastAttemptAt = now;
    }

    public void Wait(string errorCode, DateTime now)
    {
        Status = SyncEventInboxStatus.Waiting;
        ErrorCode = errorCode;
        LastAttemptAt = now;
    }

    public void MarkApplied(DateTime now)
    {
        Status = SyncEventInboxStatus.Applied;
        ErrorCode = null;
        AppliedAt = now;
        LastAttemptAt = now;
    }
}
