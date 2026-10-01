using Restaurant.Shared.Organizations;
using System;
using Volo.Abp;
using Volo.Abp.Domain.Entities.Auditing;
using Volo.Abp.MultiTenancy;

namespace Restaurant.Order.Entities;

/// <summary>Sipariş sahipliği değişikliklerinin değiştirilemez denetim kaydı.</summary>
public class OrderOwnershipTransfer : CreationAuditedAggregateRoot<Guid>, IMultiTenant, IMultiOrganizationUnit
{
    public Guid? TenantId { get; set; }

    /// <summary>Siparişin ait olduğu şube; sahiplik hedefinden bağımsız sorgu kapsamıdır.</summary>
    public Guid OrganizationUnitId { get; set; }

    public Guid OrderId { get; private set; }

    public Guid? FromOwnerOrganizationUnitId { get; private set; }

    public Guid? ToOwnerOrganizationUnitId { get; private set; }

    public long FromOwnershipVersion { get; private set; }

    public long ToOwnershipVersion { get; private set; }

    public OrderOwnershipTransferKind Kind { get; private set; }

    public DateTime OccurredAt { get; private set; }

    public Guid? TransferredByUserId { get; private set; }

    public string Reason { get; private set; } = string.Empty;

    public string? CorrelationId { get; private set; }

    protected OrderOwnershipTransfer() { }

    public OrderOwnershipTransfer(
        Guid id,
        Guid orderId,
        Guid organizationUnitId,
        Guid? fromOwnerOrganizationUnitId,
        Guid? toOwnerOrganizationUnitId,
        long fromOwnershipVersion,
        long toOwnershipVersion,
        OrderOwnershipTransferKind kind,
        DateTime occurredAt,
        Guid? transferredByUserId,
        string reason,
        string? correlationId) : base(id)
    {
        OrderId = orderId;
        OrganizationUnitId = organizationUnitId;
        FromOwnerOrganizationUnitId = fromOwnerOrganizationUnitId;
        ToOwnerOrganizationUnitId = toOwnerOrganizationUnitId;
        FromOwnershipVersion = fromOwnershipVersion;
        ToOwnershipVersion = toOwnershipVersion;
        Kind = kind;
        OccurredAt = occurredAt;
        TransferredByUserId = transferredByUserId;
        Reason = Check.NotNullOrWhiteSpace(
            reason,
            nameof(reason),
            OrderConsts.MaxOwnershipTransferReasonLength);
        CorrelationId = correlationId;
    }
}

public enum OrderOwnershipTransferKind
{
    Manual = 1,
    SynchronizedClose = 2
}
