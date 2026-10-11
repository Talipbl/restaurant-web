using System;
using Restaurant.Shared.Organizations;
using Restaurant.Sync.Bootstrap;
using Restaurant.Sync.Events;
using System.Text.Json;
using Volo.Abp.Domain.Entities;
using Volo.Abp.MultiTenancy;

namespace Restaurant.Sync.Entities;

/// <summary>
/// Kutuda, iş işlemiyle aynı kayıtta yazılmış ve buluta gönderilmeyi bekleyen olay. Zarfın kutu
/// kimliği dışındaki alanlarını ve gövdeyi taşır; kutu kimliği gönderim anında eklenir, çünkü kimlik
/// bilgisi yenilenebilir ve olayın özeti onu kapsamaz.
/// </summary>
public class SyncEventOutbox : BasicAggregateRoot<Guid>, IMultiTenant, IMultiOrganizationUnit
{
    public const int MaxStreamIdLength = 128;
    public const int MaxEventTypeLength = 64;
    public const int MaxPayloadHashLength = 64;
    public const int MaxLastErrorLength = 1024;

    public Guid? TenantId { get; set; }

    public Guid OrganizationUnitId { get; set; }

    public string StreamId { get; private set; } = null!;

    public long StreamSeq { get; private set; }

    /// <summary>
    /// Şubenin komut ve olaylarının ortak sırası. Gönderici, kendinden küçük sıralı bir komut bulutta
    /// kabul edilmeden olayı göndermez; komut göndericisi de aynı kuralı olaylara uygular.
    /// </summary>
    public long BranchSeq { get; private set; }

    /// <summary>
    /// Olay, şube sırasında kendinden önce gelen bütün olaylar bulutta kabul edilmeden gönderilmez
    /// (<see cref="SyncEventTypes.WaitsForBranch"/>). Beklerken yalnız kendi akışı durur.
    /// </summary>
    public bool WaitsForBranch { get; private set; }

    public string EventType { get; private set; } = null!;

    public int SchemaVersion { get; private set; }

    public DateTime OccurredAt { get; private set; }

    public Guid? ActorUserId { get; private set; }

    public Guid? TerminalId { get; private set; }

    public Guid? CausationId { get; private set; }

    public string PayloadHash { get; private set; } = null!;

    public string BodyJson { get; private set; } = null!;

    public SyncEventOutboxStatus Status { get; private set; }

    public int AttemptCount { get; private set; }

    public DateTime? NextAttemptAt { get; private set; }

    public DateTime? LastAttemptAt { get; private set; }

    public DateTime? SentAt { get; private set; }

    public string? LastError { get; private set; }

    protected SyncEventOutbox() { }

    public SyncEventOutbox(
        Guid eventId,
        Guid? tenantId,
        Guid organizationUnitId,
        string streamId,
        long streamSeq,
        long branchSeq,
        string eventType,
        int schemaVersion,
        DateTime occurredAt,
        Guid? actorUserId,
        Guid? terminalId,
        Guid? causationId,
        BootstrapRow body,
        bool waitsForBranch = false) : base(eventId)
    {
        if (streamSeq <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(streamSeq));
        }

        if (branchSeq <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(branchSeq));
        }

        TenantId = tenantId;
        OrganizationUnitId = organizationUnitId;
        StreamId = streamId;
        StreamSeq = streamSeq;
        BranchSeq = branchSeq;
        WaitsForBranch = waitsForBranch;
        EventType = eventType;
        SchemaVersion = schemaVersion;
        OccurredAt = occurredAt;
        ActorUserId = actorUserId;
        TerminalId = terminalId;
        CausationId = causationId;
        PayloadHash = SyncEventPayloadHasher.Compute(body);
        BodyJson = JsonSerializer.Serialize(body, BootstrapJson.Options);
        Status = SyncEventOutboxStatus.Pending;
    }

    /// <summary>Gönderilecek olay; kutu kimliği gönderim anında verilir.</summary>
    public SyncEvent ToEvent(Guid boxId)
    {
        return new SyncEvent
        {
            Envelope = new SyncEventEnvelope
            {
                EventId = Id,
                StreamId = StreamId,
                StreamSeq = StreamSeq,
                EventType = EventType,
                SchemaVersion = SchemaVersion,
                OccurredAt = OccurredAt,
                BoxId = boxId,
                TenantId = TenantId,
                OrganizationUnitId = OrganizationUnitId,
                ActorUserId = ActorUserId,
                TerminalId = TerminalId,
                CausationId = CausationId,
                PayloadHash = PayloadHash
            },
            Body = JsonSerializer.Deserialize<BootstrapRow>(BodyJson, BootstrapJson.Options)!
        };
    }

    public bool IsDue(DateTime now) =>
        Status == SyncEventOutboxStatus.Pending && (!NextAttemptAt.HasValue || NextAttemptAt.Value <= now);

    public void MarkSent(DateTime now)
    {
        Status = SyncEventOutboxStatus.Sent;
        SentAt = now;
        LastAttemptAt = now;
        NextAttemptAt = null;
        LastError = null;
    }

    /// <summary>
    /// Geçici ret: bekleme ilk denemede <paramref name="baseDelay"/>, her denemede ikiye katlanır ve
    /// <paramref name="maxDelay"/>'i geçmez.
    /// </summary>
    public void FailTransient(string? error, DateTime now, TimeSpan baseDelay, TimeSpan maxDelay)
    {
        AttemptCount = checked(AttemptCount + 1);
        LastAttemptAt = now;
        LastError = Truncate(error);

        var delay = baseDelay;
        for (var i = 1; i < AttemptCount && delay < maxDelay; i++)
        {
            delay += delay;
        }

        NextAttemptAt = now + (delay > maxDelay ? maxDelay : delay);
    }

    public void Reject(string? error, DateTime now)
    {
        AttemptCount = checked(AttemptCount + 1);
        Status = SyncEventOutboxStatus.Rejected;
        LastAttemptAt = now;
        NextAttemptAt = null;
        LastError = Truncate(error);
    }

    private static string? Truncate(string? value) =>
        value is { Length: > MaxLastErrorLength } ? value[..MaxLastErrorLength] : value;
}
