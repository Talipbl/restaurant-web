using Microsoft.AspNetCore.Authorization;
using Restaurant.Devices.Entities;
using Restaurant.Devices.Permissions;
using Restaurant.Shared.Organizations;
using Restaurant.Sync.Bootstrap;
using Restaurant.Sync.Dtos;
using Restaurant.Sync.Services;
using System;
using System.Threading.Tasks;
using Volo.Abp.Data;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.MultiTenancy;

namespace Restaurant.Sync.Application.Services
{
    /// <summary>
    /// Geçişi yürüten host'un kiracı onayını inceleme yüzeyi. Kutu önce kiracılar arasında
    /// bulunur, onay sorgusu daha sonra kutunun kendi kiracı bağlamında çalıştırılır.
    /// </summary>
    public class HostCutoverAuthorizationAppService : AppService, IHostCutoverAuthorizationAppService
    {
        private readonly CutoverAuthorizationManager _authorizationManager;
        private readonly IRepository<BranchBox, Guid> _boxRepository;
        private readonly IDataFilter _dataFilter;
        private readonly ICurrentTenant _currentTenant;

        public HostCutoverAuthorizationAppService(
            CutoverAuthorizationManager authorizationManager,
            IRepository<BranchBox, Guid> boxRepository,
            IDataFilter dataFilter,
            ICurrentTenant currentTenant)
        {
            _authorizationManager = authorizationManager;
            _boxRepository = boxRepository;
            _dataFilter = dataFilter;
            _currentTenant = currentTenant;
        }

        [Authorize(Policy = DevicesPermissions.HostBranchBoxes.Default)]
        public async Task<CutoverAuthorizationDto?> GetOpenForBoxAsync(Guid boxId)
        {
            var box = await FindAcrossTenantsAsync(boxId);

            using (_currentTenant.Change(box.TenantId))
            {
                var authorization = await _authorizationManager.FindOpenAsync(box.Id);

                return authorization == null ? null : CutoverAuthorizationDtoMapper.Map(authorization);
            }
        }

        private async Task<BranchBox> FindAcrossTenantsAsync(Guid boxId)
        {
            using (_dataFilter.Disable<IMultiTenant>())
            using (_dataFilter.Disable<IMultiOrganizationUnit>())
            {
                return await _boxRepository.GetAsync(boxId);
            }
        }
    }
}
