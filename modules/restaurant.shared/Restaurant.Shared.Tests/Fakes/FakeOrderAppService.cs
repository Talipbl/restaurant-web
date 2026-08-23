using Restaurant.Order.Dtos;
using Restaurant.Order.Services;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Volo.Abp.Application.Dtos;

namespace Restaurant.Shared.Tests.Fakes
{
    /// <summary>
    /// bkz. REST-215/216/220 - SharedTestsModule, gerçek Order modülünü (+ kendi DbContext'ini) test
    /// host'a eklemek yerine bu hafif test double'ı kullanır (Inventory.Tests.Fakes.FakeOrderAppService
    /// İLE AYNI desen/gerekçe - REST-208). Yalnızca BusinessDayAppService/CashSessionAppService'in
    /// FİİLEN çağırdığı üyeler anlamlıdır; diğerleri bu pakette hiç tetiklenmez.
    /// </summary>
    public class FakeOrderAppService : IOrderAppService
    {
        private readonly Dictionary<Guid, int> _openOrderCountsByOu = new();
        private readonly Dictionary<Guid, CashSessionPaymentSummaryDto> _paymentSummariesBySession = new();
        private readonly Dictionary<Guid, BusinessDaySalesSummaryDto> _salesSummariesByOu = new();
        private readonly Dictionary<Guid, BusinessDayLineSalesDto> _lineSalesByOu = new();
        private readonly Dictionary<(Guid OrganizationUnitId, DateTime From, DateTime To), HourlyDensityFactsDto> _densityFactsByRange = new();
        private readonly Dictionary<(Guid OrganizationUnitId, DateTime From, DateTime To), KitchenPerformanceFactsDto> _kitchenPerformanceFactsByRange = new();

        public void SetOpenOrderCount(Guid organizationUnitId, int count)
        {
            _openOrderCountsByOu[organizationUnitId] = count;
        }

        public void SetCashSessionPaymentSummary(Guid cashSessionId, CashSessionPaymentSummaryDto summary)
        {
            _paymentSummariesBySession[cashSessionId] = summary;
        }

        /// <summary>bkz. REST-219 - test double, tarih aralığını YOK SAYAR; şube başına TEK bir sabit özet döner.</summary>
        public void SetBusinessDaySalesSummary(Guid organizationUnitId, BusinessDaySalesSummaryDto summary)
        {
            _salesSummariesByOu[organizationUnitId] = summary;
        }

        /// <summary>bkz. REST-222 - SetBusinessDaySalesSummary İLE AYNI desen, tarih aralığını YOK SAYAR.</summary>
        public void SetBusinessDayLineSales(Guid organizationUnitId, BusinessDayLineSalesDto lineSales)
        {
            _lineSalesByOu[organizationUnitId] = lineSales;
        }

        /// <summary>
        /// bkz. REST-224 - diğer test double setter'larının AKSİNE tarih aralığını YOK SAYMAZ, TAM
        /// eşleşme arar: SalesReportAppService.GetHourlyDensityReportAsync AYNI OU için "mevcut
        /// dönem" ve "önceki dönem" olmak üzere GetHourlyDensityFactsAsync'i İKİ FARKLI aralıkla
        /// çağırır - testin ikisini de AYRI AYRI kontrol edebilmesi gerekir.
        /// </summary>
        public void SetHourlyDensityFacts(Guid organizationUnitId, DateTime fromDateTime, DateTime toDateTime, HourlyDensityFactsDto facts)
        {
            _densityFactsByRange[(organizationUnitId, fromDateTime, toDateTime)] = facts;
        }

        /// <summary>bkz. REST-229 - SetHourlyDensityFacts İLE AYNI desen, TAM aralık eşleşmesi arar.</summary>
        public void SetKitchenPerformanceFacts(Guid organizationUnitId, DateTime fromDateTime, DateTime toDateTime, KitchenPerformanceFactsDto facts)
        {
            _kitchenPerformanceFactsByRange[(organizationUnitId, fromDateTime, toDateTime)] = facts;
        }

        public Task<int> GetOpenOrderCountAsync(Guid organizationUnitId)
        {
            return Task.FromResult(_openOrderCountsByOu.TryGetValue(organizationUnitId, out var count) ? count : 0);
        }

        public Task<CashSessionPaymentSummaryDto> GetCashSessionPaymentSummaryAsync(Guid cashSessionId)
        {
            return Task.FromResult(_paymentSummariesBySession.TryGetValue(cashSessionId, out var summary)
                ? summary
                : new CashSessionPaymentSummaryDto());
        }

        public Task<Dictionary<Guid, CashSessionPaymentSummaryDto>> GetCashSessionPaymentSummariesAsync(List<Guid> cashSessionIds)
        {
            var result = _paymentSummariesBySession
                .Where(kv => cashSessionIds.Contains(kv.Key))
                .ToDictionary(kv => kv.Key, kv => kv.Value);

            return Task.FromResult(result);
        }

        public Task<BusinessDaySalesSummaryDto> GetBusinessDaySalesSummaryAsync(Guid organizationUnitId, DateTime fromDateTime, DateTime toDateTime)
        {
            return Task.FromResult(_salesSummariesByOu.TryGetValue(organizationUnitId, out var summary)
                ? summary
                : new BusinessDaySalesSummaryDto());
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

        public Task<PagedResultDto<OrderReportListItemDto>> GetOrderReportListAsync(GetOrderReportListInput input) =>
            throw new NotImplementedException();

        public Task<OrderReportDetailDto> GetReportDetailAsync(Guid id) => throw new NotImplementedException();

        public Task<List<OpenOrderDto>> GetOpenOrdersAsync(GetOpenOrdersInput input) => throw new NotImplementedException();

        public Task<byte[]> ExportOrderReportAsync(GetOrderReportListInput input) => throw new NotImplementedException();

        public Task<BusinessDayLineSalesDto> GetBusinessDayLineSalesAsync(Guid organizationUnitId, DateTime fromDateTime, DateTime toDateTime)
        {
            return Task.FromResult(_lineSalesByOu.TryGetValue(organizationUnitId, out var lineSales)
                ? lineSales
                : new BusinessDayLineSalesDto());
        }

        public Task<CampaignUsageReportDto> GetCampaignUsageReportAsync(GetCampaignUsageReportInput input) =>
            throw new NotImplementedException();

        public Task<HourlyDensityFactsDto> GetHourlyDensityFactsAsync(Guid organizationUnitId, DateTime fromDateTime, DateTime toDateTime)
        {
            return Task.FromResult(_densityFactsByRange.TryGetValue((organizationUnitId, fromDateTime, toDateTime), out var facts)
                ? facts
                : new HourlyDensityFactsDto());
        }

        public Task<KitchenPerformanceFactsDto> GetKitchenPerformanceFactsAsync(Guid organizationUnitId, DateTime fromDateTime, DateTime toDateTime)
        {
            return Task.FromResult(_kitchenPerformanceFactsByRange.TryGetValue((organizationUnitId, fromDateTime, toDateTime), out var facts)
                ? facts
                : new KitchenPerformanceFactsDto());
        }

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
