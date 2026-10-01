using Microsoft.AspNetCore.Authorization;
using Restaurant.Order.Dtos;
using Restaurant.Order.Services;
using Restaurant.Shared.Data;
using Restaurant.Shared.Dtos;
using Restaurant.Shared.Sync;
using Restaurant.Shared.Entities;
using Restaurant.Shared.Enums;
using Restaurant.Shared.Permissions;
using Restaurant.Shared.Settings;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Volo.Abp.Application.Dtos;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Identity;
using Volo.Abp.Settings;
using Volo.Abp.Users;

namespace Restaurant.Shared.Organizations
{
    public class CashSessionAppService : AppService, ICashSessionAppService
    {
        private readonly CashSessionManager _cashSessionManager;
        private readonly BusinessDayManager _businessDayManager;
        private readonly IRepository<CashSession, Guid> _cashSessionRepository;
        private readonly IRepository<CashMovement, Guid> _cashMovementRepository;
        private readonly IRepository<IdentityUser, Guid> _userRepository;
        private readonly ICurrentOrganizationUnit _currentOu;
        private readonly IOrderAppService _orderAppService;
        private readonly ISettingProvider _settingProvider;

        public CashSessionAppService(
            CashSessionManager cashSessionManager,
            BusinessDayManager businessDayManager,
            IRepository<CashSession, Guid> cashSessionRepository,
            IRepository<CashMovement, Guid> cashMovementRepository,
            IRepository<IdentityUser, Guid> userRepository,
            ICurrentOrganizationUnit currentOu,
            IOrderAppService orderAppService,
            ISettingProvider settingProvider)
        {
            _cashSessionManager = cashSessionManager;
            _businessDayManager = businessDayManager;
            _cashSessionRepository = cashSessionRepository;
            _cashMovementRepository = cashMovementRepository;
            _userRepository = userRepository;
            _currentOu = currentOu;
            _orderAppService = orderAppService;
            _settingProvider = settingProvider;
        }

        [Authorize(Policy = SharedPermissions.CashSessions.View)]
        public async Task<CashSessionDto?> GetCurrentAsync()
        {
            var session = await _cashSessionManager.GetOpenSessionAsync(CurrentUser.GetId());
            return session == null ? null : (await MapSessionsWithUserNamesAsync(new List<CashSession> { session })).Single();
        }

        [Authorize(Policy = SharedPermissions.CashSessions.View)]
        public async Task<List<CashSessionDto>> GetOpenForCurrentOrganizationUnitAsync()
        {
            var organizationUnitId = OrganizationUnitContextGuard.GetRequiredCurrentOrganizationUnitId(_currentOu);
            var sessions = await _cashSessionRepository.GetListAsync(session =>
                session.OrganizationUnitId == organizationUnitId && session.Status == CashSessionStatus.Open);

            return await MapSessionsWithUserNamesAsync(sessions.OrderBy(session => session.OpenedAt).ToList());
        }

        [Authorize(Policy = SharedPermissions.CashSessions.View)]
        public async Task<CashSessionDto> GetAsync(Guid id)
        {
            var session = await _cashSessionManager.GetSessionAsync(id);
            var dto = (await MapSessionsWithUserNamesAsync(new List<CashSession> { session })).Single();

            if (session.Status == CashSessionStatus.Closed)
            {
                dto.PaymentBreakdown = session.GetClosingCalculation() is { } calculation
                    ? MapBreakdown(calculation)
                    : await BuildBreakdownAsync(id);
            }

            return dto;
        }

        [Authorize(Policy = SharedPermissions.CashSessions.View)]
        public async Task<List<CashMovementDto>> GetMovementsAsync(Guid cashSessionId)
        {
            var movements = await _cashMovementRepository.GetListAsync(m => m.CashSessionId == cashSessionId);
            return ObjectMapper.Map<List<CashMovement>, List<CashMovementDto>>(
                movements.OrderByDescending(m => m.CreationTime).ToList());
        }

        [Authorize(Policy = SharedPermissions.CashSessions.Open)]
        [SyncCommand("OpenCashSession", "CashSession", AggregateIdFromResult = true)]
        public async Task<CashSessionDto> OpenAsync(OpenCashSessionDto input)
        {
            var organizationUnitId = OrganizationUnitContextGuard.GetRequiredCurrentOrganizationUnitId(_currentOu);
            var cashierId = CurrentUser.GetId();

            var session = await _cashSessionManager.OpenSessionAsync(
                organizationUnitId, cashierId, input.OpeningFloat, cashierId, Restaurant.Shared.Sync.ReplayContext.GetOperationTime(Clock));

            return (await MapSessionsWithUserNamesAsync(new List<CashSession> { session })).Single();
        }

        [Authorize(Policy = SharedPermissions.CashSessions.Close)]
        [SyncCommand("CloseCashSession", "CashSession")]
        public async Task<CashSessionDto> CloseAsync(Guid id, CloseCashSessionDto input)
        {
            var breakdown = await BuildBreakdownAsync(id);

            var tipsCountTowardCash = await _settingProvider.GetAsync<bool>(SharedSettings.TipsCountTowardCash);
            var calculation = new CashSessionClosingCalculation(
                breakdown.CashAmount,
                breakdown.CardAmount,
                breakdown.MealCardAmount,
                breakdown.OtherAmount,
                breakdown.CashTipTotal,
                breakdown.CashInMovementsTotal,
                breakdown.CashOutMovementsTotal,
                tipsCountTowardCash);

            var closed = await _cashSessionManager.CloseSessionAsync(
                id, input.CountedCash, calculation, CurrentUser.GetId(), Restaurant.Shared.Sync.ReplayContext.GetOperationTime(Clock));

            var dto = (await MapSessionsWithUserNamesAsync(new List<CashSession> { closed })).Single();
            dto.PaymentBreakdown = MapBreakdown(calculation);
            return dto;
        }

        [Authorize(Policy = SharedPermissions.CashSessions.RecordMovement)]
        [SyncCommand("AddCashMovement", "CashSession", AggregateIdArgumentName = "cashSessionId")]
        public async Task<CashMovementDto> AddMovementAsync(Guid cashSessionId, AddCashMovementDto input)
        {
            var movement = await _cashSessionManager.AddMovementAsync(
                cashSessionId, (CashMovementType)input.Type, input.Amount, input.Description);

            return ObjectMapper.Map<CashMovement, CashMovementDto>(movement);
        }

        private async Task<CashSessionPaymentBreakdownDto> BuildBreakdownAsync(Guid cashSessionId)
        {
            var paymentSummary = await _orderAppService.GetCashSessionPaymentSummaryAsync(cashSessionId);
            var (cashIn, cashOut) = await _cashSessionManager.GetMovementTotalsAsync(cashSessionId);

            return new CashSessionPaymentBreakdownDto
            {
                CashAmount = paymentSummary.CashAmount,
                CardAmount = paymentSummary.CardAmount,
                MealCardAmount = paymentSummary.MealCardAmount,
                OtherAmount = paymentSummary.OtherAmount,
                CashTipTotal = paymentSummary.CashTipTotal,
                CashInMovementsTotal = cashIn,
                CashOutMovementsTotal = cashOut
            };
        }

        private static CashSessionPaymentBreakdownDto MapBreakdown(CashSessionClosingCalculation calculation)
        {
            return new CashSessionPaymentBreakdownDto
            {
                CashAmount = calculation.CashAmount,
                CardAmount = calculation.CardAmount,
                MealCardAmount = calculation.MealCardAmount,
                OtherAmount = calculation.OtherAmount,
                CashTipTotal = calculation.CashTipTotal,
                CashInMovementsTotal = calculation.CashInMovementsTotal,
                CashOutMovementsTotal = calculation.CashOutMovementsTotal,
                TipsCountTowardCash = calculation.TipsCountTowardCash
            };
        }

        [Authorize(Policy = SharedPermissions.CashSessions.View)]
        public async Task<PagedResultDto<CashSessionReportItemDto>> GetSessionReportAsync(GetCashSessionReportInput input)
        {
            var sessions = await GetFilteredClosedSessionsAsync(input);

            var totalCount = sessions.Count;
            var page = sessions
                .OrderByDescending(s => s.OpenedAt)
                .Skip(input.SkipCount)
                .Take(input.MaxResultCount)
                .ToList();

            var items = await BuildReportItemsAsync(page);
            return new PagedResultDto<CashSessionReportItemDto>(totalCount, items);
        }

        [Authorize(Policy = SharedPermissions.CashSessions.View)]
        public async Task<List<CashierComparisonDto>> GetCashierComparisonAsync(GetCashSessionReportInput input)
        {
            var sessions = await GetFilteredClosedSessionsAsync(input);
            var cashierNames = await ResolveCashierNamesAsync(sessions.Select(s => s.CashierUserId).Distinct().ToList());

            return sessions
                .GroupBy(s => s.CashierUserId)
                .Select(g =>
                {
                    var differences = g.Select(s => s.Difference ?? 0m).ToList();
                    var negativeCount = differences.Count(d => d < 0);

                    return new CashierComparisonDto
                    {
                        CashierUserId = g.Key,
                        CashierDisplayName = cashierNames.GetValueOrDefault(g.Key),
                        SessionCount = differences.Count,
                        TotalDifference = differences.Sum(),
                        AverageDifference = differences.Average(),
                        NegativeSessionCount = negativeCount,
                        // bkz. REST-220 kuralı - en az 2 kapanmış oturum VE bunların yarısından
                        // fazlası açık verdiyse "sistematik açık" olarak öne çıkar (tek seferlik bir
                        // açık, sistematik bir sorunun kanıtı değildir).
                        IsSystematicShortfall = differences.Count >= 2 && negativeCount * 2 > differences.Count
                    };
                })
                .OrderByDescending(c => c.IsSystematicShortfall)
                .ThenBy(c => c.AverageDifference)
                .ToList();
        }

        [Authorize(Policy = SharedPermissions.CashSessions.View)]
        public async Task<byte[]> ExportSessionReportAsync(GetCashSessionReportInput input)
        {
            var sessions = await GetFilteredClosedSessionsAsync(input);
            var items = await BuildReportItemsAsync(sessions.OrderByDescending(s => s.OpenedAt).ToList());

            var csv = BuildCsv(items);
            return Encoding.UTF8.GetBytes(csv);
        }

        /// <summary>
        /// Kapanmış oturumları filtreler ve döndürür. Bu metot, rapor oluşturma ve karşılaştırma işlemlerinde kullanılır.
        /// </summary>
        private async Task<List<CashSession>> GetFilteredClosedSessionsAsync(GetCashSessionReportInput input)
        {
            var organizationUnitId = input.OrganizationUnitId
                ?? OrganizationUnitContextGuard.GetRequiredCurrentOrganizationUnitId(_currentOu);

            var dayStartHour = await _businessDayManager.GetDayStartHourAsync(organizationUnitId);

            var fromDateTime = input.FromBusinessDate.ToDateTime(TimeOnly.MinValue).AddHours(dayStartHour);
            var toDateTime = input.ToBusinessDate.AddDays(1).ToDateTime(TimeOnly.MinValue).AddHours(dayStartHour);

            var queryable = await _cashSessionRepository.GetQueryableAsync();
            queryable = queryable.Where(s =>
                s.OrganizationUnitId == organizationUnitId &&
                s.Status == CashSessionStatus.Closed &&
                s.OpenedAt >= fromDateTime &&
                s.OpenedAt < toDateTime);

            if (input.CashierUserId.HasValue)
            {
                queryable = queryable.Where(s => s.CashierUserId == input.CashierUserId.Value);
            }

            return queryable.ToList();
        }

        private async Task<List<CashSessionReportItemDto>> BuildReportItemsAsync(List<CashSession> sessions)
        {
            if (sessions.Count == 0)
            {
                return new List<CashSessionReportItemDto>();
            }

            // REST-305 öncesi kapanmış kayıtlar için geriye dönük fallback korunur. Yeni
            // kapanışlarda rapor, sonradan değişebilen Payment/CashMovement tablolarına bakmaz.
            var legacySessionIds = sessions
                .Where(s => s.GetClosingCalculation() == null)
                .Select(s => s.Id)
                .ToList();
            var paymentSummaries = legacySessionIds.Count == 0
                ? new Dictionary<Guid, CashSessionPaymentSummaryDto>()
                : await _orderAppService.GetCashSessionPaymentSummariesAsync(legacySessionIds);
            var movementTotals = legacySessionIds.Count == 0
                ? new Dictionary<Guid, (decimal CashIn, decimal CashOut)>()
                : await _cashSessionManager.GetMovementTotalsBulkAsync(legacySessionIds);
            var cashierNames = await ResolveCashierNamesAsync(sessions.Select(s => s.CashierUserId).Distinct().ToList());

            return sessions.Select(s =>
            {
                var frozenCalculation = s.GetClosingCalculation();
                var paymentSummary = paymentSummaries.GetValueOrDefault(s.Id) ?? new CashSessionPaymentSummaryDto();
                var (cashIn, cashOut) = movementTotals.GetValueOrDefault(s.Id);
                var breakdown = frozenCalculation == null
                    ? new CashSessionPaymentBreakdownDto
                    {
                        CashAmount = paymentSummary.CashAmount,
                        CardAmount = paymentSummary.CardAmount,
                        MealCardAmount = paymentSummary.MealCardAmount,
                        OtherAmount = paymentSummary.OtherAmount,
                        CashTipTotal = paymentSummary.CashTipTotal,
                        CashInMovementsTotal = cashIn,
                        CashOutMovementsTotal = cashOut
                    }
                    : MapBreakdown(frozenCalculation);

                return new CashSessionReportItemDto
                {
                    Id = s.Id,
                    OrganizationUnitId = s.OrganizationUnitId,
                    CashierUserId = s.CashierUserId,
                    CashierDisplayName = cashierNames.GetValueOrDefault(s.CashierUserId),
                    OpeningFloat = s.OpeningFloat,
                    OpenedAt = s.OpenedAt,
                    ClosedAt = s.ClosedAt,
                    ClosedByUserId = s.ClosedByUserId,
                    CountedCash = s.CountedCash ?? 0m,
                    ExpectedCash = s.ExpectedCash ?? 0m,
                    Difference = s.Difference ?? 0m,
                    PaymentBreakdown = breakdown
                };
            }).ToList();
        }

        /// <summary>
        /// Verilen kullanıcı kimliklerini alır ve bunların adlarını çözümler. Kullanıcı adı yoksa kullanıcı adı yerine kullanıcı adını döndürür.
        /// </summary>
        private async Task<Dictionary<Guid, string>> ResolveCashierNamesAsync(List<Guid> cashierUserIds)
        {
            if (cashierUserIds.Count == 0)
            {
                return new Dictionary<Guid, string>();
            }

            var users = await _userRepository.GetListAsync(u => cashierUserIds.Contains(u.Id));
            return users.ToDictionary(u => u.Id, u => u.Name is { Length: > 0 } ? $"{u.Name} {u.Surname}".Trim() : u.UserName);
        }

        private async Task<List<CashSessionDto>> MapSessionsWithUserNamesAsync(List<CashSession> sessions)
        {
            var dtos = ObjectMapper.Map<List<CashSession>, List<CashSessionDto>>(sessions);
            var userIds = sessions
                .Select(session => (Guid?)session.CashierUserId)
                .Concat(sessions.Select(session => (Guid?)session.OpenedByUserId))
                .Concat(sessions.Select(session => session.ClosedByUserId))
                .Where(id => id.HasValue)
                .Select(id => id!.Value)
                .Distinct()
                .ToList();
            var names = await ResolveCashierNamesAsync(userIds);

            foreach (var dto in dtos)
            {
                dto.CashierUserName = names.GetValueOrDefault(dto.CashierUserId);
                dto.OpenedByUserName = names.GetValueOrDefault(dto.OpenedByUserId);
                dto.ClosedByUserName = dto.ClosedByUserId.HasValue
                    ? names.GetValueOrDefault(dto.ClosedByUserId.Value)
                    : null;
            }

            return dtos;
        }

        private static string BuildCsv(List<CashSessionReportItemDto> items)
        {
            var sb = new StringBuilder();
            sb.AppendLine("CashSessionId,CashierUserId,CashierName,OpenedAt,ClosedAt,OpeningFloat,ExpectedCash,CountedCash,Difference,CashAmount,CardAmount,MealCardAmount,OtherAmount,CashTipTotal,CashInMovements,CashOutMovements");

            foreach (var item in items)
            {
                sb.AppendLine(string.Join(",",
                    item.Id,
                    item.CashierUserId,
                    CsvEscape(item.CashierDisplayName ?? string.Empty),
                    item.OpenedAt.ToString("O", CultureInfo.InvariantCulture),
                    item.ClosedAt?.ToString("O", CultureInfo.InvariantCulture) ?? string.Empty,
                    item.OpeningFloat.ToString(CultureInfo.InvariantCulture),
                    item.ExpectedCash.ToString(CultureInfo.InvariantCulture),
                    item.CountedCash.ToString(CultureInfo.InvariantCulture),
                    item.Difference.ToString(CultureInfo.InvariantCulture),
                    item.PaymentBreakdown.CashAmount.ToString(CultureInfo.InvariantCulture),
                    item.PaymentBreakdown.CardAmount.ToString(CultureInfo.InvariantCulture),
                    item.PaymentBreakdown.MealCardAmount.ToString(CultureInfo.InvariantCulture),
                    item.PaymentBreakdown.OtherAmount.ToString(CultureInfo.InvariantCulture),
                    item.PaymentBreakdown.CashTipTotal.ToString(CultureInfo.InvariantCulture),
                    item.PaymentBreakdown.CashInMovementsTotal.ToString(CultureInfo.InvariantCulture),
                    item.PaymentBreakdown.CashOutMovementsTotal.ToString(CultureInfo.InvariantCulture)));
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
