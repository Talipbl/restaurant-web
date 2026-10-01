using Microsoft.AspNetCore.Mvc;
using Restaurant.Devices.Dtos;
using Restaurant.Devices.Services;
using System;
using System.Threading.Tasks;
using Volo.Abp;
using Volo.Abp.Application.Dtos;
using Volo.Abp.AspNetCore.Mvc;

namespace Restaurant.Devices.Controllers
{
    /// <summary>
    /// bkz. REST-330 - kiracının kutularının kanal sağlığı. Kutu listesini (<c>BranchBoxDto</c>)
    /// büyütmek yerine ayrı ve sayfalı uç: sekiz kanal × kutu sayısı liste cevabını sınırsız
    /// şişirirdi.
    /// </summary>
    [Area(DevicesRemoteServiceConsts.ModuleName)]
    [RemoteService(Name = DevicesRemoteServiceConsts.RemoteServiceName)]
    [Route("api/devices/branch-boxes")]
    public class BranchBoxChannelHealthController : AbpControllerBase
    {
        private readonly IBranchBoxChannelHealthAppService _channelHealthAppService;

        public BranchBoxChannelHealthController(IBranchBoxChannelHealthAppService channelHealthAppService)
        {
            _channelHealthAppService = channelHealthAppService;
        }

        [HttpGet("channel-health")]
        public Task<BranchBoxChannelHealthListResultDto> GetListAsync([FromQuery] GetBranchBoxChannelHealthListDto input)
        {
            return _channelHealthAppService.GetListAsync(input);
        }

        [HttpGet("{id}/channel-health/history")]
        public Task<PagedResultDto<BranchBoxChannelHealthHistoryDto>> GetHistoryAsync(
            Guid id,
            [FromQuery] GetBranchBoxChannelHealthHistoryDto input)
        {
            return _channelHealthAppService.GetHistoryAsync(id, input);
        }
    }

    /// <summary>
    /// bkz. REST-330 - host yüzeyi; önek <c>api/host/...</c> (bkz. <see cref="HostBranchBoxController"/>).
    /// </summary>
    [Area(DevicesRemoteServiceConsts.ModuleName)]
    [RemoteService(Name = DevicesRemoteServiceConsts.RemoteServiceName)]
    [Route("api/host/devices/branch-boxes")]
    public class HostBranchBoxChannelHealthController : AbpControllerBase
    {
        private readonly IHostBranchBoxChannelHealthAppService _channelHealthAppService;

        public HostBranchBoxChannelHealthController(IHostBranchBoxChannelHealthAppService channelHealthAppService)
        {
            _channelHealthAppService = channelHealthAppService;
        }

        [HttpGet("channel-health")]
        public Task<BranchBoxChannelHealthListResultDto> GetListAsync([FromQuery] GetHostBranchBoxChannelHealthListDto input)
        {
            return _channelHealthAppService.GetListAsync(input);
        }

        [HttpGet("{id}/channel-health/history")]
        public Task<PagedResultDto<BranchBoxChannelHealthHistoryDto>> GetHistoryAsync(
            Guid id,
            [FromQuery] GetBranchBoxChannelHealthHistoryDto input)
        {
            return _channelHealthAppService.GetHistoryAsync(id, input);
        }
    }
}
