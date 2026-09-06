using Microsoft.AspNetCore.Mvc;
using Restaurant.Order.Dtos;
using Restaurant.Order.Services;
using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Volo.Abp;
using Volo.Abp.Application.Dtos;
using Volo.Abp.AspNetCore.Mvc;

namespace Restaurant.Order.Controllers
{
    /// <summary>
    /// Sipariş, adisyon, satış, performans ve operasyonel raporlama HTTP uç noktaları.
    /// </summary>
    [Area(OrderRemoteServiceConsts.ModuleName)]
    [RemoteService(Name = OrderRemoteServiceConsts.RemoteServiceName)]
    [Route("api/order/reports")]
    public class OrderReportController : AbpControllerBase
    {
        private readonly IOrderReportAppService _orderReportAppService;

        public OrderReportController(IOrderReportAppService orderReportAppService)
        {
            _orderReportAppService = orderReportAppService;
        }

        /// <summary>bkz. REST-185 - indirimin kâr marjına etkisini (net fiyat üzerinden) raporlar.</summary>
        [HttpGet("discount-margin")]
        public async Task<DiscountMarginReportDto> GetDiscountMarginReportAsync(
            [FromQuery] DateTime fromDate, [FromQuery] DateTime toDate, [FromQuery] Guid? organizationUnitId = null)
        {
            return await _orderReportAppService.GetDiscountMarginReportAsync(fromDate, toDate, organizationUnitId);
        }

        /// <summary>bkz. REST-219 - gün sonu (Z) raporunun Satış bölümü için tek toplu sorgu (cross-module, DayEndReportGenerator tüketir).</summary>
        [HttpGet("business-day-sales-summary")]
        public async Task<BusinessDaySalesSummaryDto> GetBusinessDaySalesSummaryAsync(
            [FromQuery] Guid organizationUnitId, [FromQuery] DateTime fromDateTime, [FromQuery] DateTime toDateTime)
        {
            return await _orderReportAppService.GetBusinessDaySalesSummaryAsync(organizationUnitId, fromDateTime, toDateTime);
        }

        /// <summary>bkz. REST-222 - satış raporunun ham veri kaynağı (cross-module, Shared.SalesReportAppService tüketir).</summary>
        [HttpGet("business-day-line-sales")]
        public async Task<BusinessDayLineSalesDto> GetBusinessDayLineSalesAsync(
            [FromQuery] Guid organizationUnitId, [FromQuery] DateTime fromDateTime, [FromQuery] DateTime toDateTime)
        {
            return await _orderReportAppService.GetBusinessDayLineSalesAsync(organizationUnitId, fromDateTime, toDateTime);
        }

        /// <summary>bkz. REST-224 - saatlik satış yoğunluğu raporunun ham veri kaynağı (cross-module, Shared.SalesReportAppService tüketir).</summary>
        [HttpGet("hourly-density-facts")]
        public async Task<HourlyDensityFactsDto> GetHourlyDensityFactsAsync(
            [FromQuery] Guid organizationUnitId, [FromQuery] DateTime fromDateTime, [FromQuery] DateTime toDateTime)
        {
            return await _orderReportAppService.GetHourlyDensityFactsAsync(organizationUnitId, fromDateTime, toDateTime);
        }

        /// <summary>bkz. REST-229 - mutfak hazırlık süresi raporunun ham veri kaynağı (cross-module, Shared.KitchenPerformanceAppService tüketir).</summary>
        [HttpGet("kitchen-performance-facts")]
        public async Task<KitchenPerformanceFactsDto> GetKitchenPerformanceFactsAsync(
            [FromQuery] Guid organizationUnitId, [FromQuery] DateTime fromDateTime, [FromQuery] DateTime toDateTime)
        {
            return await _orderReportAppService.GetKitchenPerformanceFactsAsync(organizationUnitId, fromDateTime, toDateTime);
        }

        /// <summary>bkz. REST-221 - iş günü bazlı adisyon (denetim) raporu.</summary>
        [HttpGet("orders")]
        public async Task<PagedResultDto<OrderReportListItemDto>> GetOrderReportListAsync([FromQuery] GetOrderReportListInput input)
        {
            return await _orderReportAppService.GetOrderReportListAsync(input);
        }

        /// <summary>bkz. REST-221 kabul kriteri "Adisyon detayı".</summary>
        [HttpGet("orders/{id}")]
        public async Task<OrderReportDetailDto> GetReportDetailAsync(Guid id)
        {
            return await _orderReportAppService.GetReportDetailAsync(id);
        }

        /// <summary>bkz. REST-221 kabul kriteri "Açık adisyon listesi".</summary>
        [HttpGet("orders/open")]
        public async Task<List<OpenOrderDto>> GetOpenOrdersAsync([FromQuery] GetOpenOrdersInput input)
        {
            return await _orderReportAppService.GetOpenOrdersAsync(input);
        }

        /// <summary>bkz. REST-221 kabul kriteri "Yazdırma / dışa aktarım".</summary>
        [HttpGet("orders/export")]
        public async Task<FileContentResult> ExportOrderReportAsync([FromQuery] GetOrderReportListInput input)
        {
            var bytes = await _orderReportAppService.ExportOrderReportAsync(input);
            return File(bytes, "text/csv; charset=utf-8", $"adisyon-raporu-{input.FromBusinessDate:yyyy-MM-dd}-{input.ToBusinessDate:yyyy-MM-dd}.csv");
        }

        /// <summary>bkz. REST-228 - kampanya bazında kullanım/indirim/marj kırılımı.</summary>
        [HttpGet("campaign-usage")]
        public async Task<CampaignUsageReportDto> GetCampaignUsageReportAsync([FromQuery] GetCampaignUsageReportInput input)
        {
            return await _orderReportAppService.GetCampaignUsageReportAsync(input);
        }

        /// <summary>
        /// Kampanya kullanım raporunu dışa aktarır (CSV/Excel byte dizisi olarak).
        /// </summary>
        [HttpGet("campaign-usage/export")]
        public async Task<byte[]> ExportCampaignUsageReportAsync([FromQuery] GetCampaignUsageReportInput input)
        {
            return await _orderReportAppService.ExportCampaignUsageReportAsync(input);
        }

        /// <summary>bkz. REST-225 - İptal/İkram/Zayi denetim raporu.</summary>
        [HttpGet("void-comp-waste")]
        public async Task<VoidCompWasteReportDto> GetVoidCompWasteReportAsync([FromQuery] GetVoidCompWasteReportInput input)
        {
            return await _orderReportAppService.GetVoidCompWasteReportAsync(input);
        }

        /// <summary>
        /// İptal, ikram ve zayi denetim raporunu dışa aktarır.
        /// </summary>
        [HttpGet("void-comp-waste/export")]
        public async Task<byte[]> ExportVoidCompWasteReportAsync([FromQuery] GetVoidCompWasteReportInput input)
        {
            return await _orderReportAppService.ExportVoidCompWasteReportAsync(input);
        }

        /// <summary>bkz. REST-226 - masa devir hızı ve doluluk raporu.</summary>
        [HttpGet("table-turnover")]
        public async Task<TableTurnoverReportDto> GetTableTurnoverReportAsync([FromQuery] GetTableTurnoverReportInput input)
        {
            return await _orderReportAppService.GetTableTurnoverReportAsync(input);
        }

        /// <summary>
        /// Masa devir hızı ve doluluk raporunu dışa aktarır.
        /// </summary>
        [HttpGet("table-turnover/export")]
        public async Task<byte[]> ExportTableTurnoverReportAsync([FromQuery] GetTableTurnoverReportInput input)
        {
            return await _orderReportAppService.ExportTableTurnoverReportAsync(input);
        }

        /// <summary>bkz. REST-227 - bahşiş ölçüm/raporlama.</summary>
        [HttpGet("tip")]
        public async Task<TipReportDto> GetTipReportAsync([FromQuery] GetTipReportInput input)
        {
            return await _orderReportAppService.GetTipReportAsync(input);
        }

        /// <summary>
        /// Bahşiş raporunu dışa aktarır.
        /// </summary>
        [HttpGet("tip/export")]
        public async Task<byte[]> ExportTipReportAsync([FromQuery] GetTipReportInput input)
        {
            return await _orderReportAppService.ExportTipReportAsync(input);
        }

        /// <summary>bkz. REST-223 - garson performans raporu.</summary>
        [HttpGet("staff-performance")]
        public async Task<StaffPerformanceReportDto> GetStaffPerformanceReportAsync([FromQuery] GetStaffPerformanceReportInput input)
        {
            return await _orderReportAppService.GetStaffPerformanceReportAsync(input);
        }

        /// <summary>
        /// Garson ve personel performans raporunu dışa aktarır.
        /// </summary>
        [HttpGet("staff-performance/export")]
        public async Task<byte[]> ExportStaffPerformanceReportAsync([FromQuery] GetStaffPerformanceReportInput input)
        {
            return await _orderReportAppService.ExportStaffPerformanceReportAsync(input);
        }
    }
}
