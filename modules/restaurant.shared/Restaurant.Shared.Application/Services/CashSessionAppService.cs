using Microsoft.AspNetCore.Authorization;
using Restaurant.Order.Services;
using Restaurant.Shared.Data;
using Restaurant.Shared.Dtos;
using Restaurant.Shared.Entities;
using Restaurant.Shared.Enums;
using Restaurant.Shared.Permissions;
using Restaurant.Shared.Settings;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Volo.Abp.Application.Services;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Settings;
using Volo.Abp.Users;

namespace Restaurant.Shared.Organizations
{
    public class CashSessionAppService : AppService, ICashSessionAppService
    {
        private readonly CashSessionManager _cashSessionManager;
        private readonly IRepository<CashMovement, Guid> _cashMovementRepository;
        private readonly ICurrentOrganizationUnit _currentOu;
        private readonly IOrderAppService _orderAppService;
        private readonly ISettingProvider _settingProvider;

        public CashSessionAppService(
            CashSessionManager cashSessionManager,
            IRepository<CashMovement, Guid> cashMovementRepository,
            ICurrentOrganizationUnit currentOu,
            IOrderAppService orderAppService,
            ISettingProvider settingProvider)
        {
            _cashSessionManager = cashSessionManager;
            _cashMovementRepository = cashMovementRepository;
            _currentOu = currentOu;
            _orderAppService = orderAppService;
            _settingProvider = settingProvider;
        }

        [Authorize(Policy = SharedPermissions.CashSessions.View)]
        public async Task<CashSessionDto?> GetCurrentAsync()
        {
            var session = await _cashSessionManager.GetOpenSessionAsync(CurrentUser.GetId());
            return session == null ? null : ObjectMapper.Map<CashSession, CashSessionDto>(session);
        }

        [Authorize(Policy = SharedPermissions.CashSessions.View)]
        public async Task<CashSessionDto> GetAsync(Guid id)
        {
            var session = await _cashSessionManager.GetSessionAsync(id);
            var dto = ObjectMapper.Map<CashSession, CashSessionDto>(session);

            if (session.Status == CashSessionStatus.Closed)
            {
                dto.PaymentBreakdown = await BuildBreakdownAsync(id);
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
        public async Task<CashSessionDto> OpenAsync(OpenCashSessionDto input)
        {
            var organizationUnitId = OrganizationUnitContextGuard.GetRequiredCurrentOrganizationUnitId(_currentOu);
            var cashierId = CurrentUser.GetId();

            var session = await _cashSessionManager.OpenSessionAsync(
                organizationUnitId, cashierId, input.OpeningFloat, cashierId, Clock.Now);

            return ObjectMapper.Map<CashSession, CashSessionDto>(session);
        }

        /// <summary>
        /// bkz. REST-216 formülü: açılış florası + nakit satış + (ayar açıksa nakit bahşiş) +
        /// nakit girişleri - nakit çıkışları = beklenen nakit. Nakit satış/bahşiş toplamı
        /// cross-module bir sorudur (bkz. IOrderAppService.GetCashSessionPaymentSummaryAsync).
        /// </summary>
        [Authorize(Policy = SharedPermissions.CashSessions.Close)]
        public async Task<CashSessionDto> CloseAsync(Guid id, CloseCashSessionDto input)
        {
            var session = await _cashSessionManager.GetSessionAsync(id);
            var breakdown = await BuildBreakdownAsync(id);

            var tipsCountTowardCash = await _settingProvider.GetAsync<bool>(SharedSettings.TipsCountTowardCash);

            var expectedCash = session.OpeningFloat
                + breakdown.CashAmount
                + (tipsCountTowardCash ? breakdown.CashTipTotal : 0)
                + breakdown.CashInMovementsTotal
                - breakdown.CashOutMovementsTotal;

            var closed = await _cashSessionManager.CloseSessionAsync(
                id, input.CountedCash, expectedCash, CurrentUser.GetId(), Clock.Now);

            var dto = ObjectMapper.Map<CashSession, CashSessionDto>(closed);
            dto.PaymentBreakdown = breakdown;
            return dto;
        }

        [Authorize(Policy = SharedPermissions.CashSessions.RecordMovement)]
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
    }
}
