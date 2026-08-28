using Restaurant.Order.Services;
using Restaurant.Products.Services;
using Restaurant.Shared.Entities;
using Restaurant.Shared.Enums;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using Volo.Abp.DependencyInjection;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Timing;

namespace Restaurant.Shared.Organizations
{
    /// <summary>
    /// Gün sonu raporunun oluşturulması ve yeniden hesaplanması için kullanılan servis; raporun kendisi DayEndReportManager tarafından yönetilir.
    /// </summary>
    public class DayEndReportGenerator : ITransientDependency
    {
        private readonly IOrderReportQueryService _orderReportQueryService;
        private readonly IDepartmentAppService _departmentAppService;
        private readonly IRepository<CashSession, Guid> _cashSessionRepository;
        private readonly DayEndReportManager _dayEndReportManager;
        private readonly IClock _clock;

        public DayEndReportGenerator(
            IOrderReportQueryService orderReportQueryService,
            IDepartmentAppService departmentAppService,
            IRepository<CashSession, Guid> cashSessionRepository,
            DayEndReportManager dayEndReportManager,
            IClock clock)
        {
            _orderReportQueryService = orderReportQueryService;
            _departmentAppService = departmentAppService;
            _cashSessionRepository = cashSessionRepository;
            _dayEndReportManager = dayEndReportManager;
            _clock = clock;
        }

        /// <summary>
        /// Gün sonu raporunu oluşturur ve kaydeder. Bu işlem, kapalı bir iş günü için yapılır ve raporun oluşturulması sırasında yeniden hesaplama yapılmaz.
        /// </summary>
        public Task<DayEndReport> GenerateForClosedDayAsync(BusinessDay closedDay, Guid generatedByUserId)
        {
            return BuildAndPersistAsync(closedDay, generatedByUserId, isRegeneration: false);
        }

        /// <summary>
        /// Gün sonu raporunu yeniden hesaplar ve kaydeder. Bu işlem, kapalı bir iş günü için yapılır ve raporun oluşturulması sırasında yeniden hesaplama yapılmaz.
        /// </summary>
        public Task<DayEndReport> RegenerateAsync(BusinessDay closedDay, Guid regeneratedByUserId)
        {
            return BuildAndPersistAsync(closedDay, regeneratedByUserId, isRegeneration: true);
        }

        private async Task<DayEndReport> BuildAndPersistAsync(BusinessDay closedDay, Guid actingUserId, bool isRegeneration)
        {
            var fromDateTime = closedDay.OpenedAt;
            var toDateTime = closedDay.ClosedAt ?? _clock.Now;

            var salesSummary = await _orderReportQueryService.GetBusinessDaySalesSummaryAsync(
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

        /// <summary>
        /// Varyant başına ciroyu departmana göre gruplar; atanmamış varyantlar "null departman" grubunda toplanır (sessizce bir varsayılana düşürülmez).
        /// </summary>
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
