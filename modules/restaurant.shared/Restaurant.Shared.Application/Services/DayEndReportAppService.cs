using Microsoft.AspNetCore.Authorization;
using Restaurant.Shared.Dtos;
using Restaurant.Shared.Entities;
using Restaurant.Shared.Enums;
using Restaurant.Shared.Permissions;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using Volo.Abp;
using Volo.Abp.Application.Dtos;
using Volo.Abp.Application.Services;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Identity;
using Volo.Abp.Users;

namespace Restaurant.Shared.Organizations
{
    public class DayEndReportAppService : AppService, IDayEndReportAppService
    {
        private readonly DayEndReportManager _dayEndReportManager;
        private readonly DayEndReportGenerator _dayEndReportGenerator;
        private readonly IRepository<BusinessDay, Guid> _businessDayRepository;
        private readonly IRepository<DayEndReport, Guid> _reportRepository;
        private readonly IRepository<IdentityUser, Guid> _userRepository;

        public DayEndReportAppService(
            DayEndReportManager dayEndReportManager,
            DayEndReportGenerator dayEndReportGenerator,
            IRepository<BusinessDay, Guid> businessDayRepository,
            IRepository<DayEndReport, Guid> reportRepository,
            IRepository<IdentityUser, Guid> userRepository)
        {
            _dayEndReportManager = dayEndReportManager;
            _dayEndReportGenerator = dayEndReportGenerator;
            _businessDayRepository = businessDayRepository;
            _reportRepository = reportRepository;
            _userRepository = userRepository;
        }

        [Authorize(Policy = SharedPermissions.DayEndReports.View)]
        public async Task<DayEndReportDto> GetAsync(Guid id)
        {
            var report = await _dayEndReportManager.GetByBusinessDayIdAsync(id);
            return await MapToDtoAsync(report);
        }

        [Authorize(Policy = SharedPermissions.DayEndReports.View)]
        public async Task<PagedResultDto<DayEndReportDto>> GetListAsync(GetDayEndReportListInput input)
        {
            var queryable = await _reportRepository.GetQueryableAsync();

            if (input.OrganizationUnitId.HasValue)
            {
                queryable = queryable.Where(r => r.OrganizationUnitId == input.OrganizationUnitId.Value);
            }

            if (input.FromBusinessDate.HasValue)
            {
                queryable = queryable.Where(r => r.BusinessDate >= input.FromBusinessDate.Value);
            }

            if (input.ToBusinessDate.HasValue)
            {
                queryable = queryable.Where(r => r.BusinessDate <= input.ToBusinessDate.Value);
            }

            var totalCount = queryable.Count();

            var reports = queryable
                .OrderByDescending(r => r.BusinessDate)
                .Skip(input.SkipCount)
                .Take(input.MaxResultCount)
                .ToList();

            return new PagedResultDto<DayEndReportDto>(totalCount, await Task.WhenAll(reports.Select(MapToDtoAsync)));
        }

        /// <summary>bkz. REST-219 kabul kriteri - yalnızca KAPANMIŞ bir güne ait rapor yeniden hesaplanabilir.</summary>
        [Authorize(Policy = SharedPermissions.DayEndReports.Regenerate)]
        public async Task<DayEndReportDto> RegenerateAsync(Guid id)
        {
            var businessDay = await _businessDayRepository.GetAsync(id);

            if (businessDay.Status != BusinessDayStatus.Closed)
            {
                throw new BusinessException(SharedErrorCodes.DayEndReportBusinessDayNotClosed)
                    .WithData("BusinessDayId", id);
            }

            var report = await _dayEndReportGenerator.RegenerateAsync(businessDay, CurrentUser.GetId());
            return await MapToDtoAsync(report);
        }

        [Authorize(Policy = SharedPermissions.DayEndReports.View)]
        public async Task<byte[]> ExportAsync(Guid id)
        {
            var dto = await GetAsync(id);
            return Encoding.UTF8.GetBytes(BuildText(dto));
        }

        private async Task<DayEndReportDto> MapToDtoAsync(DayEndReport report)
        {
            var userIds = new[] { report.GeneratedByUserId, report.RegeneratedByUserId }
                .Where(id => id.HasValue || id != Guid.Empty).Select(id => id!.Value).Distinct().ToList();
            var users = userIds.Count == 0 ? new Dictionary<Guid, IdentityUser>() :
                (await _userRepository.GetListAsync(u => userIds.Contains(u.Id))).ToDictionary(u => u.Id);
            var dto = new DayEndReportDto
            {
                Id = report.Id,
                BusinessDayId = report.BusinessDayId,
                OrganizationUnitId = report.OrganizationUnitId,
                BusinessDate = report.BusinessDate,
                GeneratedAt = report.GeneratedAt,
                GeneratedByUserId = report.GeneratedByUserId,
                GeneratedByUserName = users.GetValueOrDefault(report.GeneratedByUserId)?.UserName,
                RegeneratedAt = report.RegeneratedAt,
                RegeneratedByUserId = report.RegeneratedByUserId,
                RegeneratedByUserName = report.RegeneratedByUserId.HasValue ? users.GetValueOrDefault(report.RegeneratedByUserId.Value)?.UserName : null,
                RegenerationCount = report.RegenerationCount,
                Sales = new DayEndReportSalesSectionDto
                {
                    GrossRevenue = report.GrossRevenue,
                    VatAmount = report.VatAmount,
                    DiscountAmount = report.DiscountAmount,
                    NetRevenueAfterDiscount = report.NetRevenueAfterDiscount,
                    NetRevenueExcludingVat = report.NetRevenueExcludingVat,
                    OrderCount = report.OrderCount,
                    // bkz. REST-219 - misafir/kuver sayısı bu sistemde takip edilmiyor; sahte bir
                    // değer üretmek yerine BİLEREK null bırakılır (bkz. DayEndReportSalesSectionDto
                    // sınıf üstü açıklaması).
                    AveragePerPerson = null,
                    PaymentBreakdown = DeserializeBreakdown(report.PaymentBreakdownJson),
                    ServiceTypeBreakdown = DeserializeBreakdown(report.ServiceTypeBreakdownJson),
                    SalesChannelBreakdown = DeserializeBreakdown(report.SalesChannelBreakdownJson)
                },
                Cash = new DayEndReportCashSectionDto
                {
                    CashSessionCount = report.CashSessionCount,
                    TotalCashDifference = report.TotalCashDifference
                },
                Operation = new DayEndReportOperationSectionDto
                {
                    CancelledOrderCount = report.CancelledOrderCount,
                    CompLineCount = report.CompLineCount,
                    CompAmount = report.CompAmount,
                    WasteLineCount = report.WasteLineCount,
                    WasteAmount = report.WasteAmount,
                    DepartmentBreakdown = DeserializeDepartmentBreakdown(report.DepartmentBreakdownJson)
                }
            };
            return dto;
        }


        private static List<AmountByKeyDto> DeserializeBreakdown(string json)
        {
            var items = JsonSerializer.Deserialize<List<JsonAmountByKey>>(json) ?? new List<JsonAmountByKey>();
            return items.Select(i => new AmountByKeyDto { Key = i.Key, Amount = i.Amount }).ToList();
        }

        private static List<DepartmentAmountDto> DeserializeDepartmentBreakdown(string json)
        {
            var items = JsonSerializer.Deserialize<List<JsonDepartmentAmount>>(json) ?? new List<JsonDepartmentAmount>();
            return items.Select(i => new DepartmentAmountDto
            {
                DepartmentId = i.DepartmentId,
                DepartmentName = i.DepartmentName,
                Amount = i.Amount
            }).ToList();
        }

        private static string BuildText(DayEndReportDto dto)
        {
            var sb = new StringBuilder();
            var ci = CultureInfo.InvariantCulture;

            sb.AppendLine($"GÜN SONU (Z) RAPORU - {dto.BusinessDate:yyyy-MM-dd}");
            sb.AppendLine($"Şube: {dto.OrganizationUnitId}");
            sb.AppendLine($"Üretim: {dto.GeneratedAt:O} (kullanıcı {dto.GeneratedByUserId})");
            if (dto.RegenerationCount > 0)
            {
                sb.AppendLine($"Yeniden hesaplandı: {dto.RegenerationCount} kez, son: {dto.RegeneratedAt:O}");
            }

            sb.AppendLine();
            sb.AppendLine("== SATIŞ ==");
            sb.AppendLine($"Brüt ciro: {dto.Sales.GrossRevenue.ToString(ci)}");
            sb.AppendLine($"KDV: {dto.Sales.VatAmount.ToString(ci)}");
            sb.AppendLine($"İndirim: {dto.Sales.DiscountAmount.ToString(ci)}");
            sb.AppendLine($"Net ciro (KDV dahil): {dto.Sales.NetRevenueAfterDiscount.ToString(ci)}");
            sb.AppendLine($"Net ciro (KDV hariç): {dto.Sales.NetRevenueExcludingVat.ToString(ci)}");
            sb.AppendLine($"Adisyon sayısı: {dto.Sales.OrderCount}");
            sb.AppendLine($"Ortalama adisyon tutarı: {dto.Sales.AverageOrderAmount.ToString(ci)}");
            foreach (var item in dto.Sales.PaymentBreakdown)
            {
                sb.AppendLine($"  Ödeme [{item.Key}]: {item.Amount.ToString(ci)}");
            }
            foreach (var item in dto.Sales.ServiceTypeBreakdown)
            {
                sb.AppendLine($"  Servis Tipi [{item.Key}]: {item.Amount.ToString(ci)}");
            }
            foreach (var item in dto.Sales.SalesChannelBreakdown)
            {
                sb.AppendLine($"  Satış Kanalı [{item.Key}]: {item.Amount.ToString(ci)}");
            }

            sb.AppendLine();
            sb.AppendLine("== KASA ==");
            sb.AppendLine($"Kasa oturumu sayısı: {dto.Cash.CashSessionCount}");
            sb.AppendLine($"Toplam açık/fazla: {dto.Cash.TotalCashDifference.ToString(ci)}");

            sb.AppendLine();
            sb.AppendLine("== OPERASYON ==");
            sb.AppendLine($"İptal edilen adisyon: {dto.Operation.CancelledOrderCount}");
            sb.AppendLine($"İkram: {dto.Operation.CompLineCount} satır, {dto.Operation.CompAmount.ToString(ci)}");
            sb.AppendLine($"Zayi: {dto.Operation.WasteLineCount} satır, {dto.Operation.WasteAmount.ToString(ci)}");
            foreach (var dept in dto.Operation.DepartmentBreakdown)
            {
                sb.AppendLine($"  Departman [{dept.DepartmentName ?? "Atanmamış"}]: {dept.Amount.ToString(ci)}");
            }

            return sb.ToString();
        }

        private record JsonAmountByKey(string Key, decimal Amount);

        private record JsonDepartmentAmount(Guid? DepartmentId, string? DepartmentName, decimal Amount);
    }
}
