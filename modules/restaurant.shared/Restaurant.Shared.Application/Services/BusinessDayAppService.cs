using Microsoft.AspNetCore.Authorization;
using Restaurant.Order.Services;
using Restaurant.Shared.Data;
using Restaurant.Shared.Dtos;
using Restaurant.Shared.Entities;
using Restaurant.Shared.Permissions;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Volo.Abp;
using Volo.Abp.Application.Dtos;
using Volo.Abp.Application.Services;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Users;

namespace Restaurant.Shared.Organizations
{
    public class BusinessDayAppService : AppService, IBusinessDayAppService
    {
        private readonly BusinessDayManager _businessDayManager;
        private readonly IRepository<BusinessDay, Guid> _businessDayRepository;
        private readonly ICurrentOrganizationUnit _currentOu;
        private readonly IOrderAppService _orderAppService;
        private readonly CashSessionManager _cashSessionManager;
        private readonly DayEndReportGenerator _dayEndReportGenerator;

        public BusinessDayAppService(
            BusinessDayManager businessDayManager,
            IRepository<BusinessDay, Guid> businessDayRepository,
            ICurrentOrganizationUnit currentOu,
            IOrderAppService orderAppService,
            CashSessionManager cashSessionManager,
            DayEndReportGenerator dayEndReportGenerator)
        {
            _businessDayManager = businessDayManager;
            _businessDayRepository = businessDayRepository;
            _currentOu = currentOu;
            _orderAppService = orderAppService;
            _cashSessionManager = cashSessionManager;
            _dayEndReportGenerator = dayEndReportGenerator;
        }

        [Authorize(Policy = SharedPermissions.BusinessDay.View)]
        public async Task<BusinessDayDto?> GetCurrentAsync()
        {
            var organizationUnitId = OrganizationUnitContextGuard.GetRequiredCurrentOrganizationUnitId(_currentOu);
            var openDay = await _businessDayManager.GetOpenDayAsync(organizationUnitId);

            return openDay == null ? null : ObjectMapper.Map<BusinessDay, BusinessDayDto>(openDay);
        }

        /// <summary>Geçmiş iş günü kayıtları, en yeni önce (bkz. REST-215 kabul kriteri - kim ne zaman açmış/kapatmış).</summary>
        [Authorize(Policy = SharedPermissions.BusinessDay.View)]
        public async Task<PagedResultDto<BusinessDayDto>> GetListAsync(PagedAndSortedResultRequestDto input)
        {
            var organizationUnitId = OrganizationUnitContextGuard.GetRequiredCurrentOrganizationUnitId(_currentOu);

            var queryable = await _businessDayRepository.GetQueryableAsync();
            queryable = queryable.Where(d => d.OrganizationUnitId == organizationUnitId);

            var totalCount = queryable.Count();

            var days = queryable
                .OrderByDescending(d => d.BusinessDate)
                .Skip(input.SkipCount)
                .Take(input.MaxResultCount)
                .ToList();

            var dtos = ObjectMapper.Map<List<BusinessDay>, List<BusinessDayDto>>(days);
            return new PagedResultDto<BusinessDayDto>(totalCount, dtos);
        }

        [Authorize(Policy = SharedPermissions.BusinessDay.Open)]
        public async Task<BusinessDayDto> OpenAsync()
        {
            var organizationUnitId = OrganizationUnitContextGuard.GetRequiredCurrentOrganizationUnitId(_currentOu);

            var day = await _businessDayManager.OpenDayAsync(organizationUnitId, CurrentUser.GetId(), Clock.Now);
            return ObjectMapper.Map<BusinessDay, BusinessDayDto>(day);
        }

        [Authorize(Policy = SharedPermissions.BusinessDay.Close)]
        public async Task<BusinessDayDto> CloseAsync()
        {
            var organizationUnitId = OrganizationUnitContextGuard.GetRequiredCurrentOrganizationUnitId(_currentOu);

            // bkz. REST-215 kabul kriteri - açık adisyon varken gün kapatılamaz (StockCountAppService.
            // StartAsync ile AYNI cross-module desen, REST-208).
            var openOrderCount = await _orderAppService.GetOpenOrderCountAsync(organizationUnitId);
            if (openOrderCount > 0)
            {
                throw new BusinessException(SharedErrorCodes.BusinessDayHasOpenOrders)
                    .WithData("OpenOrderCount", openOrderCount);
            }

            // bkz. REST-216 kabul kriteri - açık kasa oturumu varken gün sonu alınamaz. CashSession
            // AYNI modülde (Shared) olduğundan cross-module AppService çağrısı GEREKMEZ, domain
            // servisi doğrudan kullanılır (IOrderAppService.GetOpenOrderCountAsync'in AKSİNE).
            var openCashSessions = await _cashSessionManager.GetOpenSessionsForBranchAsync(organizationUnitId);
            if (openCashSessions.Count > 0)
            {
                throw new BusinessException(SharedErrorCodes.BusinessDayHasOpenCashSessions)
                    .WithData("OpenCashSessionCount", openCashSessions.Count);
            }

            var day = await _businessDayManager.CloseDayAsync(organizationUnitId, CurrentUser.GetId(), Clock.Now);

            // bkz. REST-219 - gün sonu (Z) raporu TAM OLARAK burada, gün kapandıktan HEMEN SONRA
            // (açık adisyon/kasa oturumu kontrolleri zaten geçmişken) üretilip kalıcılaştırılır -
            // kabul kriteri "açık adisyon/kasa oturumu varken üretilemiyor" böylece yapısal olarak
            // garanti edilir (ayrı bir kontrol tekrarına gerek yok).
            await _dayEndReportGenerator.GenerateForClosedDayAsync(day, CurrentUser.GetId());

            return ObjectMapper.Map<BusinessDay, BusinessDayDto>(day);
        }

        [Authorize(Policy = SharedPermissions.BusinessDay.ManageSettings)]
        public async Task<BranchDaySettingsDto> GetSettingsAsync()
        {
            var organizationUnitId = OrganizationUnitContextGuard.GetRequiredCurrentOrganizationUnitId(_currentOu);
            var dayStartHour = await _businessDayManager.GetDayStartHourAsync(organizationUnitId);

            return new BranchDaySettingsDto
            {
                OrganizationUnitId = organizationUnitId,
                DayStartHour = dayStartHour
            };
        }

        [Authorize(Policy = SharedPermissions.BusinessDay.ManageSettings)]
        public async Task<BranchDaySettingsDto> UpdateSettingsAsync(UpdateBranchDaySettingsDto input)
        {
            var organizationUnitId = OrganizationUnitContextGuard.GetRequiredCurrentOrganizationUnitId(_currentOu);
            var settings = await _businessDayManager.UpdateDayStartHourAsync(organizationUnitId, input.DayStartHour);

            return new BranchDaySettingsDto
            {
                OrganizationUnitId = settings.OrganizationUnitId,
                DayStartHour = settings.DayStartHour
            };
        }
    }
}
