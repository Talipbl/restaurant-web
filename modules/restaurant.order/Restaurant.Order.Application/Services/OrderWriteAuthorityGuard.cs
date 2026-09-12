using Restaurant.Order.Entities;
using Restaurant.Shared.Authority;
using Restaurant.Shared.Organizations;
using System;
using System.Threading.Tasks;
using Volo.Abp;
using Volo.Abp.DependencyInjection;

namespace Restaurant.Order.Services;

/// <summary>Order mutasyonlarının tek-yazar ve fencing kontrolü.</summary>
public class OrderWriteAuthorityGuard : ITransientDependency
{
    private readonly IWriteAuthorityContext _writeAuthorityContext;
    private readonly IBranchOperationGuard _branchOperationGuard;

    public OrderWriteAuthorityGuard(
        IWriteAuthorityContext writeAuthorityContext,
        IBranchOperationGuard branchOperationGuard)
    {
        _writeAuthorityContext = writeAuthorityContext;
        _branchOperationGuard = branchOperationGuard;
    }

    /// <summary>
    /// bkz. REST-319 - yazma kontrolünün TAM hâli: önce şube geçiş kilidi, sonra sahiplik ve
    /// fencing. Mutasyonlar bunu çağırmalıdır.
    ///
    /// <para>
    /// Stok etkili yollar cutover'ı zaten <c>OrderManager</c>'daki
    /// <c>EnsureStockOperationsAllowedAsync</c> üzerinden görür; bu metot stok etkisi OLMAYAN
    /// mutasyonları (not, servis tipi, masa değişimi) da kilide bağlar.
    /// </para>
    /// </summary>
    public virtual async Task EnsureCanWriteAsync(Entities.Order order)
    {
        ArgumentNullException.ThrowIfNull(order);

        await _branchOperationGuard.EnsureBranchWritesAllowedAsync(order.OrganizationUnitId);

        EnsureCanWrite(order);
    }

    /// <summary>
    /// Sahiplik ve fencing kontrolü. <b>Cutover kilidini kontrol ETMEZ</b> — mutasyonlar
    /// <see cref="EnsureCanWriteAsync"/> çağırmalıdır.
    /// </summary>
    public virtual void EnsureCanWrite(Entities.Order order)
    {
        if (AggregateAuthorityPolicy.GetDefaultAuthority(order.GetType()) != WriteAuthorityKind.Branch)
        {
            throw new InvalidOperationException($"{order.GetType().Name} is not registered as branch-owned.");
        }

        var authority = _writeAuthorityContext.Current;

        if (authority.ExpectedOwnershipVersion.HasValue &&
            authority.ExpectedOwnershipVersion.Value != order.OwnershipVersion)
        {
            throw new BusinessException(OrderErrorCodes.OrderOwnershipVersionMismatch)
                .WithData("OrderId", order.Id)
                .WithData("ExpectedOwnershipVersion", authority.ExpectedOwnershipVersion.Value)
                .WithData("ActualOwnershipVersion", order.OwnershipVersion);
        }

        var isAllowed = order.OwnerOrganizationUnitId switch
        {
            null => authority.Kind == WriteAuthorityKind.Cloud,
            var owner => authority.Kind == WriteAuthorityKind.Branch &&
                         authority.OrganizationUnitId == owner
        };

        if (isAllowed)
        {
            return;
        }

        throw new BusinessException(OrderErrorCodes.OrderWriteAuthorityMismatch)
            .WithData("OrderId", order.Id)
            .WithData("OwnerOrganizationUnitId", order.OwnerOrganizationUnitId)
            .WithData("OwnershipVersion", order.OwnershipVersion)
            .WithData("CurrentAuthority", authority.Kind.ToString())
            .WithData("CurrentOrganizationUnitId", authority.OrganizationUnitId);
    }
}
