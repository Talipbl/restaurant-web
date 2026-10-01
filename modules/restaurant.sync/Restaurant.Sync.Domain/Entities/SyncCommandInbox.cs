using System;
using Restaurant.Shared.Organizations;
using Volo.Abp.Domain.Entities;
using Volo.Abp.MultiTenancy;

namespace Restaurant.Sync.Entities;

/// <summary>Silinmeyen teslim kaydı; başarısız kayıt da şube sırasını tutar.</summary>
public class SyncCommandInbox : AggregateRoot<Guid>, IMultiTenant, IMultiOrganizationUnit
{
    public Guid? TenantId { get; set; }
    public Guid OrganizationUnitId { get; set; }
    public Guid BoxId { get; private set; }
    public Guid CommandId { get; private set; }
    public Guid AggregateId { get; private set; }
    public long Seq { get; private set; }
    public string EnvelopeHash { get; private set; } = null!;
    public string PayloadJson { get; private set; } = null!;
    public string EnvelopeJson { get; private set; } = null!;
    public string? ResultJson { get; private set; }
    public string? LineIdMapJson { get; private set; }
    public string? ErrorCode { get; private set; }
    public DateTime FirstAttemptAt { get; private set; }
    /// <summary>Komutun bulut API'sine ilk ulaştığı değişmez zaman.</summary>
    public DateTime CloudReceivedAt { get; private set; }
    public DateTime LastAttemptAt { get; private set; }
    public bool Applied { get; private set; }

    protected SyncCommandInbox() { }

    public SyncCommandInbox(Guid id, Guid? tenantId, Guid branchId, Guid boxId, Guid commandId,
        Guid aggregateId, long seq, string envelopeHash, string payloadJson, DateTime now, string envelopeJson = "{}") : base(id)
    {
        TenantId = tenantId;
        OrganizationUnitId = branchId;
        BoxId = boxId;
        CommandId = commandId;
        AggregateId = aggregateId;
        Seq = seq;
        EnvelopeHash = envelopeHash;
        PayloadJson = payloadJson;
        EnvelopeJson = envelopeJson;
        CloudReceivedAt = FirstAttemptAt = LastAttemptAt = now;
    }

    public void Complete(string resultJson, string lineIdMapJson, DateTime now)
    {
        if (Applied) throw new InvalidOperationException("Uygulanmış komut değiştirilemez.");
        ResultJson = resultJson;
        LineIdMapJson = lineIdMapJson;
        Applied = true;
        ErrorCode = null;
        LastAttemptAt = now;
    }

    public void Fail(string errorCode, DateTime now)
    {
        if (Applied) throw new InvalidOperationException("Uygulanmış komut başarısız yapılamaz.");
        ErrorCode = errorCode;
        LastAttemptAt = now;
    }
}
