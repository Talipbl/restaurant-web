using Microsoft.AspNetCore.Authorization;
using Restaurant.Devices.ChannelHealth;
using Restaurant.Devices.Dtos;
using Restaurant.Devices.Entities;
using Restaurant.Devices.Permissions;
using Restaurant.Shared.Organizations;
using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Volo.Abp.Application.Dtos;
using Volo.Abp.Data;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.MultiTenancy;

namespace Restaurant.Devices.Services
{
    /// <summary>
    /// bkz. REST-330 - kiracı yüzeyi. <b>Kiracı filtresi AÇIK kalır</b>; yalnız şube filtresi
    /// kapatılır ki yönetici aktif şubesini değiştirmeden bütün şubelerini görebilsin
    /// (<see cref="BranchBoxAppService.GetListAsync"/> ile aynı kapsam).
    /// </summary>
    [Authorize(Policy = DevicesPermissions.BranchBoxes.Default)]
    public class BranchBoxChannelHealthAppService : AppService, IBranchBoxChannelHealthAppService
    {
        private readonly BranchBoxChannelHealthQuery _query;
        private readonly BranchBoxChannelHealthManager _channelHealthManager;
        private readonly IRepository<BranchBox, Guid> _boxRepository;
        private readonly IDataFilter _dataFilter;

        public BranchBoxChannelHealthAppService(
            BranchBoxChannelHealthQuery query,
            BranchBoxChannelHealthManager channelHealthManager,
            IRepository<BranchBox, Guid> boxRepository,
            IDataFilter dataFilter)
        {
            _query = query;
            _channelHealthManager = channelHealthManager;
            _boxRepository = boxRepository;
            _dataFilter = dataFilter;
        }

        public async Task<BranchBoxChannelHealthListResultDto> GetListAsync(GetBranchBoxChannelHealthListDto input)
        {
            if (!await _channelHealthManager.IsEnabledAsync(CurrentTenant.Id))
            {
                return Disabled();
            }

            using (_dataFilter.Disable<IMultiOrganizationUnit>())
            {
                return await _query.GetListAsync(input);
            }
        }

        public async Task<PagedResultDto<BranchBoxChannelHealthHistoryDto>> GetHistoryAsync(
            Guid branchBoxId,
            GetBranchBoxChannelHealthHistoryDto input)
        {
            if (!await _channelHealthManager.IsEnabledAsync(CurrentTenant.Id))
            {
                return new PagedResultDto<BranchBoxChannelHealthHistoryDto>();
            }

            using (_dataFilter.Disable<IMultiOrganizationUnit>())
            {
                // Kutu kiracı filtresiyle aranır: başka kiracının kutusu 404 verir, geçmişi
                // kimlikle tahmin edilerek okunamaz.
                var box = await _boxRepository.GetAsync(branchBoxId);

                return await _query.GetHistoryAsync(box.Id, input);
            }
        }

        private static BranchBoxChannelHealthListResultDto Disabled() =>
            new()
            {
                IsEnabled = false,
                TotalCount = 0,
                Items = new List<BranchBoxHealthSummaryDto>()
            };
    }

    /// <summary>
    /// bkz. REST-330 - host yüzeyi. Kiracı filtresi <b>kontrollü</b> kapatılır; kiracıya ait
    /// ikincil okumalar (eşik ayarları, hedefler) değerlendirmede o kutunun kiracı bağlamında
    /// yapılır (bkz. <see cref="BranchBoxChannelHealthManager"/>).
    /// </summary>
    [Authorize(Policy = DevicesPermissions.HostBranchBoxes.Default)]
    public class HostBranchBoxChannelHealthAppService : AppService, IHostBranchBoxChannelHealthAppService
    {
        private readonly BranchBoxChannelHealthQuery _query;
        private readonly IRepository<BranchBox, Guid> _boxRepository;
        private readonly IDataFilter _dataFilter;

        public HostBranchBoxChannelHealthAppService(
            BranchBoxChannelHealthQuery query,
            IRepository<BranchBox, Guid> boxRepository,
            IDataFilter dataFilter)
        {
            _query = query;
            _boxRepository = boxRepository;
            _dataFilter = dataFilter;
        }

        public async Task<BranchBoxChannelHealthListResultDto> GetListAsync(GetHostBranchBoxChannelHealthListDto input)
        {
            using (_dataFilter.Disable<IMultiTenant>())
            using (_dataFilter.Disable<IMultiOrganizationUnit>())
            {
                return await _query.GetListAsync(input, input.TenantId);
            }
        }

        public async Task<PagedResultDto<BranchBoxChannelHealthHistoryDto>> GetHistoryAsync(
            Guid branchBoxId,
            GetBranchBoxChannelHealthHistoryDto input)
        {
            using (_dataFilter.Disable<IMultiTenant>())
            using (_dataFilter.Disable<IMultiOrganizationUnit>())
            {
                var box = await _boxRepository.GetAsync(branchBoxId);

                return await _query.GetHistoryAsync(box.Id, input);
            }
        }
    }
}
