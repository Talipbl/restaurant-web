using Restaurant.Order.Dtos;
using Restaurant.Order.Services;
using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Volo.Abp.Application.Dtos;

namespace Restaurant.Inventory.Tests.Fakes
{
    /// <summary>
    /// bkz. REST-208 - Inventory.Tests, gerçek Order modülünü (+ kendi DbContext'ini) test host'a
    /// eklemek yerine bu hafif test double'ı kullanır: Inventory'nin "yalnızca Order.Contracts'a
    /// bağımlı" mimari sınırı testlerde de korunur. Yalnızca StockCountAppService.StartAsync'in
    /// kullandığı GetOpenOrderCountAsync anlamlıdır; diğer üyeler bu test paketinde hiç çağrılmaz.
    /// </summary>
    public class FakeOrderAppService : IOrderAppService
    {
        private readonly Dictionary<Guid, int> _openOrderCountsByOu = new();

        public void SetOpenOrderCount(Guid organizationUnitId, int count)
        {
            _openOrderCountsByOu[organizationUnitId] = count;
        }

        public Task<int> GetOpenOrderCountAsync(Guid organizationUnitId)
        {
            return Task.FromResult(_openOrderCountsByOu.TryGetValue(organizationUnitId, out var count) ? count : 0);
        }

        public Task<OrderDto> GetAsync(Guid id) => throw new NotImplementedException();

        public Task<PagedResultDto<OrderDto>> GetListAsync(GetOrderListDto input) => throw new NotImplementedException();

        public Task<OrderDto> CreateAsync(CreateOrderDto input) => throw new NotImplementedException();

        public Task<OrderDto> UpdateServiceContextAsync(Guid id, UpdateOrderServiceContextDto input) => throw new NotImplementedException();

        public Task<OrderDto> AddLineAsync(Guid id, AddOrderLineDto input) => throw new NotImplementedException();

        public Task<OrderDto> RemoveLineAsync(Guid id, int lineId) => throw new NotImplementedException();

        public Task<OrderDto> CloseAsync(Guid id) => throw new NotImplementedException();

        public Task<OrderDto> CancelAsync(Guid id, CancelOrderDto input) => throw new NotImplementedException();

        public Task<OrderDto> FireLinesAsync(Guid id, OrderLineIdsDto input) => throw new NotImplementedException();

        public Task<OrderDto> StartPreparingLinesAsync(Guid id, OrderLineIdsDto input) => throw new NotImplementedException();

        public Task<OrderDto> MarkLinesReadyAsync(Guid id, OrderLineIdsDto input) => throw new NotImplementedException();

        public Task<OrderDto> MarkLinesDeliveredAsync(Guid id, OrderLineIdsDto input) => throw new NotImplementedException();

        public Task<OrderDto> DeliverLinesDirectlyAsync(Guid id, OrderLineIdsDto input) => throw new NotImplementedException();

        public Task<OrderDto> VoidLineAsync(Guid id, int lineId) => throw new NotImplementedException();

        public Task<OrderDto> CompLineAsync(Guid id, int lineId) => throw new NotImplementedException();

        public Task<OrderDto> WasteLineAsync(Guid id, int lineId, WasteOrderLineDto input) => throw new NotImplementedException();

        public Task<OrderDto> AddPaymentAsync(Guid id, AddPaymentDto input) => throw new NotImplementedException();

        public Task<OrderDto> ApplyDiscountAsync(Guid id, ApplyDiscountDto input) => throw new NotImplementedException();

        public Task<DiscountMarginReportDto> GetDiscountMarginReportAsync(DateTime fromDate, DateTime toDate, Guid? organizationUnitId = null) =>
            throw new NotImplementedException();

        public Task<CashSessionPaymentSummaryDto> GetCashSessionPaymentSummaryAsync(Guid cashSessionId) =>
            throw new NotImplementedException();

        public Task<Dictionary<Guid, CashSessionPaymentSummaryDto>> GetCashSessionPaymentSummariesAsync(List<Guid> cashSessionIds) =>
            throw new NotImplementedException();

        public Task<BusinessDaySalesSummaryDto> GetBusinessDaySalesSummaryAsync(Guid organizationUnitId, DateTime fromDateTime, DateTime toDateTime) =>
            throw new NotImplementedException();

        public Task<PagedResultDto<OrderReportListItemDto>> GetOrderReportListAsync(GetOrderReportListInput input) =>
            throw new NotImplementedException();

        public Task<OrderReportDetailDto> GetReportDetailAsync(Guid id) => throw new NotImplementedException();

        public Task<List<OpenOrderDto>> GetOpenOrdersAsync(GetOpenOrdersInput input) => throw new NotImplementedException();

        public Task<byte[]> ExportOrderReportAsync(GetOrderReportListInput input) => throw new NotImplementedException();

        public Task<BusinessDayLineSalesDto> GetBusinessDayLineSalesAsync(Guid organizationUnitId, DateTime fromDateTime, DateTime toDateTime) =>
            throw new NotImplementedException();

        public Task<HourlyDensityFactsDto> GetHourlyDensityFactsAsync(Guid organizationUnitId, DateTime fromDateTime, DateTime toDateTime) =>
            throw new NotImplementedException();

        public Task<KitchenPerformanceFactsDto> GetKitchenPerformanceFactsAsync(Guid organizationUnitId, DateTime fromDateTime, DateTime toDateTime) =>
            throw new NotImplementedException();

        public Task<CampaignUsageReportDto> GetCampaignUsageReportAsync(GetCampaignUsageReportInput input) =>
            throw new NotImplementedException();

        public Task<byte[]> ExportCampaignUsageReportAsync(GetCampaignUsageReportInput input) => throw new NotImplementedException();

        public Task<VoidCompWasteReportDto> GetVoidCompWasteReportAsync(GetVoidCompWasteReportInput input) =>
            throw new NotImplementedException();

        public Task<byte[]> ExportVoidCompWasteReportAsync(GetVoidCompWasteReportInput input) => throw new NotImplementedException();

        public Task<TableTurnoverReportDto> GetTableTurnoverReportAsync(GetTableTurnoverReportInput input) =>
            throw new NotImplementedException();

        public Task<byte[]> ExportTableTurnoverReportAsync(GetTableTurnoverReportInput input) => throw new NotImplementedException();

        public Task<TipReportDto> GetTipReportAsync(GetTipReportInput input) => throw new NotImplementedException();

        public Task<byte[]> ExportTipReportAsync(GetTipReportInput input) => throw new NotImplementedException();

        public Task<StaffPerformanceReportDto> GetStaffPerformanceReportAsync(GetStaffPerformanceReportInput input) =>
            throw new NotImplementedException();

        public Task<byte[]> ExportStaffPerformanceReportAsync(GetStaffPerformanceReportInput input) => throw new NotImplementedException();
    }
}
