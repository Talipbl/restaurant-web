using Microsoft.AspNetCore.Mvc;
using Restaurant.Shared.Dtos;
using Restaurant.Shared.Organizations;
using System.Threading.Tasks;
using Volo.Abp;
using Volo.Abp.AspNetCore.Mvc;

namespace Restaurant.Shared.Controllers
{
    /// <summary>bkz. IKitchenPerformanceAppService sınıf üstü açıklaması (REST-229) - mutfak hazırlık süresi raporu.</summary>
    [Area(SharedRemoteServiceConsts.ModuleName)]
    [RemoteService(Name = SharedRemoteServiceConsts.RemoteServiceName)]
    [Route("api/shared/kitchen-performance")]
    public class KitchenPerformanceController : AbpControllerBase
    {
        private readonly IKitchenPerformanceAppService _kitchenPerformanceAppService;

        public KitchenPerformanceController(IKitchenPerformanceAppService kitchenPerformanceAppService)
        {
            _kitchenPerformanceAppService = kitchenPerformanceAppService;
        }

        [HttpGet]
        public async Task<KitchenPerformanceReportDto> GetAsync([FromQuery] GetKitchenPerformanceReportInput input)
        {
            return await _kitchenPerformanceAppService.GetAsync(input);
        }

        [HttpGet("export")]
        public async Task<byte[]> ExportAsync([FromQuery] GetKitchenPerformanceReportInput input)
        {
            return await _kitchenPerformanceAppService.ExportAsync(input);
        }
    }
}
