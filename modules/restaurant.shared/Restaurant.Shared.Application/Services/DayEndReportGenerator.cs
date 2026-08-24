using Restaurant.Order.Services;
using Restaurant.Products.Services;
using Restaurant.Shared.Entities;
using Restaurant.Shared.Enums;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using Volo.Abp.Data;
using Volo.Abp.DependencyInjection;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Timing;

namespace Restaurant.Shared.Organizations
{
    /// <summary>
    /// bkz. REST-219 - gün sonu (Z) raporunun ÜÇ modülden (Order: satış/ödeme/servis-kanal
    /// kırılımı, Product: varyant->departman eşlemesi, Shared: kasa oturumları) veri toplayıp
    /// DayEndReportManager'a kalıcılaştırmak üzere teslim eden orkestrasyon. Bilinçli olarak bir
    /// AppService DEĞİLDİR (IApplicationService değil, ITransientDependency) - ABP'nin otomatik
    /// HTTP API üretiminden KAÇINMAK için: bu sınıfın TEK giriş noktası
    /// BusinessDayAppService.CloseAsync (ilk üretim) ve DayEndReportAppService.RegenerateAsync
    /// (açıkça işaretli yeniden hesaplama) olmalı, doğrudan bir HTTP uç noktası OLMAMALI.
    /// </summary>
    public class DayEndReportGenerator : ITransientDependency
    {
        private readonly IOrderReportAppService _orderReportAppService;
        private readonly IDepartmentAppService _departmentAppService;
        private readonly IRepository<CashSession, Guid> _cashSessionRepository;
        private readonly DayEndReportManager _dayEndReportManager;
        private readonly IClock _clock;

        public DayEndReportGenerator(
            IOrderReportAppService orderReportAppService,
            IDepartmentAppService departmentAppService,
            IRepository<CashSession, Guid> cashSessionRepository,
            DayEndReportManager dayEndReportManager,
            IClock clock)
        {
            _orderReportAppService = orderReportAppService;
            _departmentAppService = departmentAppService;
            _cashSessionRepository = cashSessionRepository;
            _dayEndReportManager = dayEndReportManager;
            _clock = clock;
        }

        /// <summary>bkz. BusinessDayAppService.CloseAsync - GÜN KAPANDIKTAN HEMEN SONRA, ilk (ve normal akışta TEK) üretim.</summary>
        public Task<DayEndReport> GenerateForClosedDayAsync(BusinessDay closedDay, Guid generatedByUserId)
        {
            return BuildAndPersistAsync(closedDay, generatedByUserId, isRegeneration: false);
        }

        /// <summary>bkz. DayEndReportAppService.RegenerateAsync - açıkça işaretli yeniden hesaplama.</summary>
        public Task<DayEndReport> RegenerateAsync(BusinessDay closedDay, Guid regeneratedByUserId)
        {
            return BuildAndPersistAsync(closedDay, regeneratedByUserId, isRegeneration: true);
        }

        private async Task<DayEndReport> BuildAndPersistAsync(BusinessDay closedDay, Guid actingUserId, bool isRegeneration)
        {
            // bkz. REST-219 - iş gününün GERÇEK açık kaldığı aralık (BusinessDay.OpenedAt/ClosedAt),
            // DayStartHour'dan yeniden türetilen teorik bir aralıktan DAHA DOĞRUDUR (o gün fiilen ne
            // zaman açılıp kapandığını birebir yansıtır).
            var fromDateTime = closedDay.OpenedAt;
            var toDateTime = closedDay.ClosedAt ?? _clock.Now;

            var salesSummary = await _orderReportAppService.GetBusinessDaySalesSummaryAsync(
                closedDay.OrganizationUnitId, fromDateTime, toDateTime);

            var departmentBreakdown = await BuildDepartmentBreakdownAsync(salesSummary.VariantSales);

            var cashSessions = await _cashSessionRepository.GetListAsync(s =>
                s.OrganizationUnitId == closedDay.OrganizationUnitId &&
                s.Status == CashSessionStatus.Closed &&
                s.OpenedAt >= fromDateTime &&
                s.OpenedAt < toDateTime);

            var data = new DayEndReportData
            {
                GrossRevenue = salesSummary.GrossRevenue,
                VatAmount = salesSummary.VatAmount,
                DiscountAmount = salesSummary.DiscountAmount,
                CompAmount = salesSummary.CompAmount,
                CompLineCount = salesSummary.CompLineCount,
                WasteAmount = salesSummary.WasteAmount,
                WasteLineCount = salesSummary.WasteLineCount,
                NetRevenueAfterDiscount = salesSummary.NetRevenueAfterDiscount,
                NetRevenueExcludingVat = salesSummary.NetRevenueExcludingVat,
                OrderCount = salesSummary.OrderCount,
                CancelledOrderCount = salesSummary.CancelledOrderCount,
                PaymentBreakdownJson = JsonSerializer.Serialize(new[]
                {
                    new AmountByKey("Cash", salesSummary.CashAmount),
                    new AmountByKey("Card", salesSummary.CardAmount),
                    new AmountByKey("MealCard", salesSummary.MealCardAmount),
                    new AmountByKey("Other", salesSummary.OtherAmount)
                }),
                ServiceTypeBreakdownJson = JsonSerializer.Serialize(
                    salesSummary.RevenueByServiceType.Select(kv => new AmountByKey(kv.Key.ToString(), kv.Value))),
                SalesChannelBreakdownJson = JsonSerializer.Serialize(
                    salesSummary.RevenueBySalesChannel.Select(kv => new AmountByKey(kv.Key.ToString(), kv.Value))),
                CashSessionCount = cashSessions.Count,
                TotalCashDifference = cashSessions.Sum(s => s.Difference ?? 0m),
                DepartmentBreakdownJson = JsonSerializer.Serialize(departmentBreakdown)
            };

            return isRegeneration
                ? await _dayEndReportManager.RegenerateAsync(closedDay.Id, data, actingUserId, _clock.Now)
                : await _dayEndReportManager.CreateAsync(
                    closedDay.OrganizationUnitId, closedDay.Id, closedDay.BusinessDate, data, actingUserId, _clock.Now);
        }

        /// <summary>bkz. REST-218/219 - varyant başına ciroyu departmana göre gruplar; atanmamış varyantlar "null departman" grubunda toplanır (sessizce bir varsayılana düşürülmez).</summary>
        private async Task<List<DepartmentAmount>> BuildDepartmentBreakdownAsync(List<Restaurant.Order.Dtos.VariantSalesDto> variantSales)
        {
            if (variantSales.Count == 0)
            {
                return new List<DepartmentAmount>();
            }

            var variantIds = variantSales.Select(v => v.ProductVariantId).ToList();
            var variantDepartments = await _departmentAppService.GetVariantDepartmentsAsync(variantIds);
            var departmentByVariant = variantDepartments.ToDictionary(v => v.ProductVariantId, v => v);

            return variantSales
                .GroupBy(v =>
                {
                    var match = departmentByVariant.GetValueOrDefault(v.ProductVariantId);
                    return (DepartmentId: match?.DepartmentId, DepartmentName: match?.DepartmentName);
                })
                .Select(g => new DepartmentAmount(g.Key.DepartmentId, g.Key.DepartmentName, g.Sum(v => v.Amount)))
                .OrderByDescending(d => d.Amount)
                .ToList();
        }

        private record AmountByKey(string Key, decimal Amount);

        private record DepartmentAmount(Guid? DepartmentId, string? DepartmentName, decimal Amount);
    }
}
