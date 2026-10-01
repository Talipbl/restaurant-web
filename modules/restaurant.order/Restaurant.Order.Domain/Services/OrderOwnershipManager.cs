using Restaurant.Order.Entities;
using System;
using System.Threading.Tasks;
using Volo.Abp;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Domain.Services;
using Volo.Abp.Identity;

namespace Restaurant.Order.Services;

/// <summary>
/// Senkron uygulayıcısının sahipliği güvenli biçimde bırakabildiği domain sınırı. HTTP yüzeyine
/// açılmaz; REST-299 inbox işlemi kapanış replay'iyle aynı Unit of Work içinde çağıracaktır.
/// </summary>
public class OrderOwnershipManager : DomainService
{
    private readonly IRepository<OrderOwnershipTransfer, Guid> _transferRepository;
    private readonly IRepository<OrganizationUnit, Guid> _organizationUnitRepository;

    public OrderOwnershipManager(
        IRepository<OrderOwnershipTransfer, Guid> transferRepository,
        IRepository<OrganizationUnit, Guid> organizationUnitRepository)
    {
        _transferRepository = transferRepository;
        _organizationUnitRepository = organizationUnitRepository;
    }

    public virtual async Task<OrderOwnershipTransfer> TransferAsync(
        Entities.Order order,
        Guid targetOrganizationUnitId,
        long expectedOwnershipVersion,
        Guid? transferredByUserId,
        string reason,
        string? correlationId)
    {
        if (targetOrganizationUnitId == Guid.Empty ||
            !await _organizationUnitRepository.AnyAsync(x => x.Id == targetOrganizationUnitId))
        {
            throw new BusinessException(OrderErrorCodes.OrderOwnershipTransferNotAllowed)
                .WithData("TargetOrganizationUnitId", targetOrganizationUnitId);
        }

        var previousOwner = order.OwnerOrganizationUnitId;
        var previousVersion = order.OwnershipVersion;
        var now = Clock.Now;

        order.TransferOwnership(targetOrganizationUnitId, now, expectedOwnershipVersion);

        var transfer = CreateTransfer(
            order,
            previousOwner,
            previousVersion,
            OrderOwnershipTransferKind.Manual,
            now,
            transferredByUserId,
            reason,
            correlationId);

        await _transferRepository.InsertAsync(transfer, autoSave: false);
        return transfer;
    }

    public virtual async Task<OrderOwnershipTransfer> ReleaseAfterSuccessfulSyncAsync(
        Entities.Order order,
        Guid ownerOrganizationUnitId,
        long expectedOwnershipVersion,
        Guid? synchronizedByUserId,
        string correlationId)
    {
        var previousOwner = order.OwnerOrganizationUnitId;
        var previousVersion = order.OwnershipVersion;

        order.ReleaseOwnershipAfterSuccessfulSync(
            ownerOrganizationUnitId,
            expectedOwnershipVersion,
            Clock.Now);

        var transfer = CreateTransfer(
            order,
            previousOwner,
            previousVersion,
            OrderOwnershipTransferKind.SynchronizedClose,
            Clock.Now,
            synchronizedByUserId,
            "Successful close replay",
            correlationId);

        await _transferRepository.InsertAsync(transfer, autoSave: false);
        return transfer;
    }

    private OrderOwnershipTransfer CreateTransfer(
        Entities.Order order,
        Guid? previousOwner,
        long previousVersion,
        OrderOwnershipTransferKind kind,
        DateTime occurredAt,
        Guid? transferredByUserId,
        string reason,
        string? correlationId)
    {
        return new OrderOwnershipTransfer(
            GuidGenerator.Create(),
            order.Id,
            order.OrganizationUnitId,
            previousOwner,
            order.OwnerOrganizationUnitId,
            previousVersion,
            order.OwnershipVersion,
            kind,
            occurredAt,
            transferredByUserId,
            reason,
            correlationId)
        {
            TenantId = order.TenantId
        };
    }
}
