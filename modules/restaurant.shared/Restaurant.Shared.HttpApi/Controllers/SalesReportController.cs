using Microsoft.AspNetCore.Mvc;
using Restaurant.Shared.Dtos;
using Restaurant.Shared.Organizations;
using System.Collections.Generic;
using System.Threading.Tasks;
using Volo.Abp;
using Volo.Abp.AspNetCore.Mvc;

namespace Restaurant.Shared.Controllers
{
    /// <summary>bkz. ISalesReportAppService sınıf üstü açıklaması (REST-222/224) - günlük satış raporu ve saatlik satış yoğunluğu (gün×saat ısı haritası).</summary>
    [Area(SharedRemoteServiceConsts.ModuleName)]
    [RemoteService(Name = SharedRemoteServiceConsts.RemoteServiceName)]
    [Route("api/shared/sales-report")]
    public class SalesReportController : AbpControllerBase
    {
        private readonly ISalesReportAppService _salesReportAppService;

        public SalesReportController(ISalesReportAppService salesReportAppService)
        {
            _salesReportAppService = salesReportAppService;
        }

        [HttpGet]
        public async Task<SalesReportDto> GetAsync([FromQuery] GetSalesReportInput input)
        {
            return await _salesReportAppService.GetAsync(input);
        }

        /// <summary>bkz. SalesReportDto - kombo bileşen dağılımı kabul kriteri gereği TAMAMEN ayrı bir görünüm.</summary>
        [HttpGet("combo-component-breakdown")]
        public async Task<List<ComboComponentBreakdownDto>> GetComboComponentBreakdownAsync([FromQuery] GetSalesReportInput input)
        {
            return await _salesReportAppService.GetComboComponentBreakdownAsync(input);
        }

        [HttpGet("export")]
        public async Task<byte[]> ExportAsync([FromQuery] GetSalesReportInput input)
        {
            return await _salesReportAppService.ExportAsync(input);
        }

        /// <summary>bkz. REST-224 - saatlik satış yoğunluğu (gün×saat ısı haritası); departman/servis tipi/kanal kırılımı ve dönem karşılaştırması.</summary>
        [HttpGet("hourly-density")]
        public async Task<HourlyDensityReportDto> GetHourlyDensityReportAsync([FromQuery] GetHourlyDensityReportInput input)
        {
            return await _salesReportAppService.GetHourlyDensityReportAsync(input);
        }

        [HttpGet("hourly-density/export")]
        public async Task<byte[]> ExportHourlyDensityReportAsync([FromQuery] GetHourlyDensityReportInput input)
        {
            return await _salesReportAppService.ExportHourlyDensityReportAsync(input);
        }
    }
}
