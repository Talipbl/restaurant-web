using Restaurant.Order.Dtos;
using Restaurant.Order.Services;
using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Volo.Abp.Application.Dtos;

namespace Restaurant.Shared.Tests.Fakes
{
    /// <summary>
    /// bkz. REST-215 sonrası refactor - IOrderAppService'ten ayrışan IOrderReportAppService'in test
    /// double'ı (FakeOrderAppService İLE AYNI desen/gerekçe). Yalnızca SalesReportAppService/
    /// KitchenPerformanceAppService/DayEndReportGenerator'ın FİİLEN çağırdığı üyeler anlamlıdır.
    /// bkz. REST-263 - o üç tüketici artık [Authorize] OLMAYAN IOrderReportQueryService'e enjekte
    /// ediliyor (permission-coupling regresyonu, bkz. IOrderReportQueryService sınıf üstü açıklaması);
    /// bu sahte sınıf İKİ arayüzü de (imzalar birebir aynı) TEK bir implementasyonla karşılar, böylece
    /// testler AYNI singleton örnek üzerinden hem eski hem yeni arayüz referanslarını görür
    /// (bkz. SharedTestsModule.ConfigureFakeOrderReportAppService).
    /// </summary>
    public class FakeOrderReportAppService : IOrderReportAppService, IOrderReportQueryService
    {
        private readonly Dictionary<Guid, BusinessDaySalesSummaryDto> _salesSummariesByOu = new();
        private readonly Dictionary<Guid, BusinessDayLineSalesDto> _lineSalesByOu = new();
        private readonly Dictionary<(Guid OrganizationUnitId, DateTime From, DateTime To), HourlyDensityFactsDto> _densityFactsByRange = new();
        private readonly Dictionary<(Guid OrganizationUnitId, DateTime From, DateTime To), KitchenPerformanceFactsDto> _kitchenPerformanceFactsByRange = new();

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

        public Task<BusinessDaySalesSummaryDto> GetBusinessDaySalesSummaryAsync(Guid organizationUnitId, DateTime fromDateTime, DateTime toDateTime)
        {
            return Task.FromResult(_salesSummariesByOu.TryGetValue(organizationUnitId, out var summary)
                ? summary
                : new BusinessDaySalesSummaryDto());
        }

        public Task<BusinessDayLineSalesDto> GetBusinessDayLineSalesAsync(Guid organizationUnitId, DateTime fromDateTime, DateTime toDateTime)
        {
            return Task.FromResult(_lineSalesByOu.TryGetValue(organizationUnitId, out var lineSales)
                ? lineSales
                : new BusinessDayLineSalesDto());
        }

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

        public Task<DiscountMarginReportDto> GetDiscountMarginReportAsync(DateTime fromDate, DateTime toDate, Guid? organizationUnitId = null) =>
            throw new NotImplementedException();

        public Task<PagedResultDto<OrderReportListItemDto>> GetOrderReportListAsync(GetOrderReportListInput input) =>
            throw new NotImplementedException();

        public Task<OrderReportDetailDto> GetReportDetailAsync(Guid id) => throw new NotImplementedException();

        public Task<List<OpenOrderDto>> GetOpenOrdersAsync(GetOpenOrdersInput input) => throw new NotImplementedException();

        public Task<byte[]> ExportOrderReportAsync(GetOrderReportListInput input) => throw new NotImplementedException();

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
