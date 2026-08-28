using Microsoft.AspNetCore.Authorization;
using Restaurant.Order.Dtos;
using Restaurant.Order.Features;
using Restaurant.Order.Services;
using Restaurant.Products.Dtos;
using Restaurant.Products.Services;
using Restaurant.Shared.Data;
using Restaurant.Shared.Dtos;
using Restaurant.Shared.Permissions;
using Restaurant.Shared.Settings;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Volo.Abp;
using Volo.Abp.Application.Services;
using Volo.Abp.Settings;

namespace Restaurant.Shared.Organizations
{
    public class KitchenPerformanceAppService : AppService, IKitchenPerformanceAppService
    {
        private readonly IOrderReportQueryService _orderReportQueryService;
        private readonly IDepartmentAppService _departmentAppService;
        private readonly BusinessDayManager _businessDayManager;
        private readonly ICurrentOrganizationUnit _currentOu;

        public KitchenPerformanceAppService(
            IOrderReportQueryService orderReportQueryService,
            IDepartmentAppService departmentAppService,
            BusinessDayManager businessDayManager,
            ICurrentOrganizationUnit currentOu)
        {
            _orderReportQueryService = orderReportQueryService;
            _departmentAppService = departmentAppService;
            _businessDayManager = businessDayManager;
            _currentOu = currentOu;
        }

        [Authorize(Policy = SharedPermissions.KitchenPerformance.View)]
        public virtual async Task<KitchenPerformanceReportDto> GetAsync(GetKitchenPerformanceReportInput input)
        {
            // Order modülü kapalıyken kısmi veri döndürmek yerine hangi modülün
            // kapalı olduğunu açıkça söyleyen bir hata fırlatılır. Veri kaybolmaz.
            if (!await FeatureChecker.IsEnabledAsync(OrderFeatures.GroupName))
            {
                throw new BusinessException(SharedErrorCodes.ReportRequiresDisabledModule)
                    .WithData("ModuleFeature", "Order");
            }

            var organizationUnitId = input.OrganizationUnitId
                ?? OrganizationUnitContextGuard.GetRequiredCurrentOrganizationUnitId(_currentOu);

            var dayStartHour = await _businessDayManager.GetDayStartHourAsync(organizationUnitId);
            var fromDateTime = input.FromBusinessDate.ToDateTime(TimeOnly.MinValue).AddHours(dayStartHour);
            var toDateTime = input.ToBusinessDate.AddDays(1).ToDateTime(TimeOnly.MinValue).AddHours(dayStartHour);

            var facts = await _orderReportQueryService.GetKitchenPerformanceFactsAsync(organizationUnitId, fromDateTime, toDateTime);
            var thresholdMinutes = await SettingProvider.GetAsync<int>(SharedSettings.KitchenPrepTimeThresholdMinutes);

            var variantIds = facts.Lines.Select(l => l.ProductVariantId).Distinct().ToList();
            var departmentByVariant = (await _departmentAppService.GetVariantDepartmentsAsync(variantIds))
                .ToDictionary(d => d.ProductVariantId);
            var lines = facts.Lines
                .Where(l => !input.ProductVariantId.HasValue || l.ProductVariantId == input.ProductVariantId.Value)
                .Where(l => !input.Hour.HasValue || l.Hour == input.Hour.Value)
                .Where(l => !input.DepartmentId.HasValue ||
                    (departmentByVariant.TryGetValue(l.ProductVariantId, out var department) &&
                     department.DepartmentId == input.DepartmentId.Value))
                .ToList();

            return new KitchenPerformanceReportDto
            {
                Overall = BuildMetrics(lines),
                ByDepartment = BuildDepartmentBreakdown(lines, departmentByVariant),
                ByVariant = BuildVariantBreakdown(lines),
                ByHour = BuildHourlyBreakdown(lines),
                PrepTimeThresholdMinutes = thresholdMinutes,
                OverThreshold = lines
                    .Where(l => l.PrepMinutes > thresholdMinutes)
                    .Select(l => new OverThresholdLineDto
                    {
                        OrderId = l.OrderId,
                        ProductVariantId = l.ProductVariantId,
                        ProductVariantName = l.ProductVariantName,
                        PrepMinutes = l.PrepMinutes
                    })
                    .OrderByDescending(l => l.PrepMinutes)
                    .ToList()
            };
        }

        [Authorize(Policy = SharedPermissions.KitchenPerformance.View)]
        public virtual async Task<byte[]> ExportAsync(GetKitchenPerformanceReportInput input)
        {
            var report = await GetAsync(input);
            return Encoding.UTF8.GetBytes(BuildCsv(report));
        }

        private static DurationMetricsDto BuildMetrics(IEnumerable<LinePrepFactDto> lines)
        {
            var list = lines.ToList();

            return new DurationMetricsDto
            {
                LineCount = list.Count,
                AveragePrepMinutes = AverageOrZero(list.Select(l => l.PrepMinutes)),
                AverageServiceDelayMinutes = AverageOrZero(list.Select(l => l.ServiceDelayMinutes)),
                AverageTotalMinutes = AverageOrZero(list.Select(l => l.TotalMinutes))
            };
        }

        private static List<DepartmentDurationItemDto> BuildDepartmentBreakdown(
            List<LinePrepFactDto> lines, Dictionary<Guid, VariantDepartmentDto> departmentByVariant)
        {
            return lines
                .GroupBy(l =>
                {
                    var department = departmentByVariant.GetValueOrDefault(l.ProductVariantId);
                    return (DepartmentId: department?.DepartmentId, DepartmentName: department?.DepartmentName);
                })
                .Select(g => new DepartmentDurationItemDto
                {
                    DepartmentId = g.Key.DepartmentId,
                    DepartmentName = g.Key.DepartmentName,
                    Metrics = BuildMetrics(g)
                })
                .OrderByDescending(d => d.Metrics.AveragePrepMinutes)
                .ToList();
        }

        private static List<VariantDurationItemDto> BuildVariantBreakdown(List<LinePrepFactDto> lines)
        {
            return lines
                .GroupBy(l => l.ProductVariantId)
                .Select(g => new VariantDurationItemDto
                {
                    ProductVariantId = g.Key,
                    ProductVariantName = g.First().ProductVariantName,
                    Metrics = BuildMetrics(g)
                })
                .OrderByDescending(v => v.Metrics.AveragePrepMinutes)
                .ToList();
        }

        private static List<HourlyDurationItemDto> BuildHourlyBreakdown(List<LinePrepFactDto> lines)
        {
            return lines
                .GroupBy(l => l.Hour)
                .Select(g => new HourlyDurationItemDto { Hour = g.Key, Metrics = BuildMetrics(g) })
                .OrderBy(h => h.Hour)
                .ToList();
        }

        private static decimal AverageOrZero(IEnumerable<decimal> values)
        {
            var list = values.ToList();
            return list.Count == 0 ? 0 : Math.Round(list.Average(), 2, MidpointRounding.AwayFromZero);
        }

        private static string BuildCsv(KitchenPerformanceReportDto report)
        {
            var sb = new StringBuilder();
            var ci = CultureInfo.InvariantCulture;

            sb.AppendLine("== GENEL ==");
            sb.AppendLine("LineCount,AveragePrepMinutes,AverageServiceDelayMinutes,AverageTotalMinutes");
            sb.AppendLine(string.Join(",",
                report.Overall.LineCount, report.Overall.AveragePrepMinutes.ToString(ci),
                report.Overall.AverageServiceDelayMinutes.ToString(ci), report.Overall.AverageTotalMinutes.ToString(ci)));

            sb.AppendLine();
            sb.AppendLine("== DEPARTMAN ==");
            sb.AppendLine("DepartmentName,LineCount,AveragePrepMinutes,AverageServiceDelayMinutes,AverageTotalMinutes");
            foreach (var item in report.ByDepartment)
            {
                sb.AppendLine(string.Join(",",
                    CsvEscape(item.DepartmentName ?? "Atanmamış"), item.Metrics.LineCount,
                    item.Metrics.AveragePrepMinutes.ToString(ci), item.Metrics.AverageServiceDelayMinutes.ToString(ci),
                    item.Metrics.AverageTotalMinutes.ToString(ci)));
            }

            sb.AppendLine();
            sb.AppendLine("== URUN VARYANTI ==");
            sb.AppendLine("ProductVariantId,ProductVariantName,LineCount,AveragePrepMinutes,AverageServiceDelayMinutes,AverageTotalMinutes");
            foreach (var item in report.ByVariant)
            {
                sb.AppendLine(string.Join(",",
                    item.ProductVariantId, CsvEscape(item.ProductVariantName ?? string.Empty), item.Metrics.LineCount,
                    item.Metrics.AveragePrepMinutes.ToString(ci), item.Metrics.AverageServiceDelayMinutes.ToString(ci),
                    item.Metrics.AverageTotalMinutes.ToString(ci)));
            }

            sb.AppendLine();
            sb.AppendLine("== SAAT DILIMI ==");
            sb.AppendLine("Hour,LineCount,AveragePrepMinutes,AverageServiceDelayMinutes,AverageTotalMinutes");
            foreach (var item in report.ByHour)
            {
                sb.AppendLine(string.Join(",",
                    item.Hour, item.Metrics.LineCount, item.Metrics.AveragePrepMinutes.ToString(ci),
                    item.Metrics.AverageServiceDelayMinutes.ToString(ci), item.Metrics.AverageTotalMinutes.ToString(ci)));
            }

            sb.AppendLine();
            sb.AppendLine($"== ESIK ASIMI (> {report.PrepTimeThresholdMinutes} dk) ==");
            sb.AppendLine("OrderId,ProductVariantId,ProductVariantName,PrepMinutes");
            foreach (var item in report.OverThreshold)
            {
                sb.AppendLine(string.Join(",", item.OrderId, item.ProductVariantId, CsvEscape(item.ProductVariantName ?? string.Empty), item.PrepMinutes.ToString(ci)));
            }

            return sb.ToString();
        }

        private static string CsvEscape(string value)
        {
            return value.Contains(',') || value.Contains('"') || value.Contains('\n')
                ? $"\"{value.Replace("\"", "\"\"")}\""
                : value;
        }
    }
}
