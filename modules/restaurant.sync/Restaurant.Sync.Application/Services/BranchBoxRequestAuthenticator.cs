using System;
using System.Threading.Tasks;
using Restaurant.Devices.Entities;
using Restaurant.Devices.Enums;
using Restaurant.Devices.Services;
using Restaurant.Shared.Organizations;
using Volo.Abp.Data;
using Volo.Abp.DependencyInjection;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.MultiTenancy;
using Volo.Abp.Uow;

namespace Restaurant.Sync.Services;

/// <summary>
/// Kutudan buluta gelen isteğin kutu kimliğini doğrular: kutu var, iptal edilmemiş, kiracısı ve
/// şubesi istektekiyle aynı ve kimlik bilgisi geçerli. Komut ve olay uçları aynı kuralı kullanır.
/// </summary>
public class BranchBoxRequestAuthenticator : ITransientDependency
{
    private readonly IUnitOfWorkManager _unitOfWorkManager;
    private readonly IDataFilter _dataFilter;
    private readonly IRepository<BranchBox, Guid> _boxes;
    private readonly BranchBoxManager _boxManager;

    public BranchBoxRequestAuthenticator(
        IUnitOfWorkManager unitOfWorkManager,
        IDataFilter dataFilter,
        IRepository<BranchBox, Guid> boxes,
        BranchBoxManager boxManager)
    {
        _unitOfWorkManager = unitOfWorkManager;
        _dataFilter = dataFilter;
        _boxes = boxes;
        _boxManager = boxManager;
    }

    /// <summary>Doğrulanan kutu; doğrulanamazsa <c>null</c>.</summary>
    public async Task<BranchBox?> AuthenticateAsync(Guid boxId, Guid? tenantId, Guid organizationUnitId, string credential)
    {
        using var authentication = _unitOfWorkManager.Begin(requiresNew: true, isTransactional: false);
        using (_dataFilter.Disable<IMultiOrganizationUnit>())
        using (_dataFilter.Disable<IMultiTenant>())
        {
            // Kiracı ve şube çağrı gövdesinden değil, sabit zamanlı sır doğrulanan kutu kaydından gelir.
            var box = await _boxes.FindAsync(boxId);
            if (box == null || box.Status == BranchBoxStatus.Revoked || box.TenantId != tenantId ||
                box.OrganizationUnitId != organizationUnitId ||
                !await _boxManager.ValidateCredentialAsync(boxId, credential))
            {
                return null;
            }

            await authentication.CompleteAsync();
            return box;
        }
    }
}
