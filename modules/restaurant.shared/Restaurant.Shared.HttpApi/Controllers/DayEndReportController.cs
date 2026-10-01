using Microsoft.AspNetCore.Mvc;
using Restaurant.Shared.Dtos;
using Restaurant.Shared.Organizations;
using System;
using System.Threading.Tasks;
using Volo.Abp;
using Volo.Abp.Application.Dtos;
using Volo.Abp.AspNetCore.Mvc;

namespace Restaurant.Shared.Controllers
{
    /// <summary>Gün sonu raporu görüntüleme, listeleme ve dışa aktarma.</summary>
    [Area(SharedRemoteServiceConsts.ModuleName)]
    [RemoteService(Name = SharedRemoteServiceConsts.RemoteServiceName)]
    [Route("api/shared/day-end-reports")]
    public class DayEndReportController : AbpControllerBase
    {
        private readonly IDayEndReportAppService _dayEndReportAppService;

        public DayEndReportController(IDayEndReportAppService dayEndReportAppService)
        {
            _dayEndReportAppService = dayEndReportAppService;
        }

        [HttpGet("{id}")]
        public async Task<DayEndReportDto> GetAsync(Guid id)
        {
            return await _dayEndReportAppService.GetAsync(id);
        }

        [HttpGet]
        public async Task<PagedResultDto<DayEndReportDto>> GetListAsync([FromQuery] GetDayEndReportListInput input)
        {
            return await _dayEndReportAppService.GetListAsync(input);
        }

        /// <summary>Yalnızca kapanmış bir günün raporu yeniden hesaplanabilir.</summary>
        [HttpPost("{id}/regenerate")]
        public async Task<DayEndReportDto> RegenerateAsync(Guid id)
        {
            return await _dayEndReportAppService.RegenerateAsync(id);
        }

        /// <summary>Raporu yazdırma ve dışa aktarma desteği.</summary>
        [HttpGet("{id}/export")]
        public async Task<FileContentResult> ExportAsync(Guid id)
        {
            var bytes = await _dayEndReportAppService.ExportAsync(id);
            return File(bytes, "text/plain; charset=utf-8", $"gun-sonu-z-raporu-{id}.txt");
        }
    }
}
