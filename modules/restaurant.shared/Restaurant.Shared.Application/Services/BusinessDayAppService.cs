using Microsoft.AspNetCore.Authorization;
using Restaurant.Order.Features;
using Restaurant.Shared.Data;
using Restaurant.Shared.Dtos;
using Restaurant.Shared.Sync;
using Restaurant.Shared.Entities;
using Restaurant.Shared.Permissions;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Volo.Abp;
using Volo.Abp.Application.Dtos;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Identity;
using Volo.Abp.Users;

namespace Restaurant.Shared.Organizations
{
    public class BusinessDayAppService : AppService, IBusinessDayAppService
    {
        private readonly BusinessDayManager _businessDayManager;
        private readonly IRepository<BusinessDay, Guid> _businessDayRepository;
        private readonly IRepository<IdentityUser, Guid> _userRepository;
        private readonly ICurrentOrganizationUnit _currentOu;
        private readonly IOpenOrderCountProvider _openOrderCountProvider;
        private readonly CashSessionManager _cashSessionManager;
        private readonly DayEndReportGenerator _dayEndReportGenerator;

        public BusinessDayAppService(
            BusinessDayManager businessDayManager,
            IRepository<BusinessDay, Guid> businessDayRepository,
            IRepository<IdentityUser, Guid> userRepository,
            ICurrentOrganizationUnit currentOu,
            IOpenOrderCountProvider openOrderCountProvider,
            CashSessionManager cashSessionManager,
            DayEndReportGenerator dayEndReportGenerator)
        {
            _businessDayManager = businessDayManager;
            _businessDayRepository = businessDayRepository;
            _userRepository = userRepository;
            _currentOu = currentOu;
            _openOrderCountProvider = openOrderCountProvider;
            _cashSessionManager = cashSessionManager;
            _dayEndReportGenerator = dayEndReportGenerator;
        }

        [Authorize(Policy = SharedPermissions.BusinessDay.View)]
        public async Task<BusinessDayDto?> GetCurrentAsync()
        {
            var organizationUnitId = OrganizationUnitContextGuard.GetRequiredCurrentOrganizationUnitId(_currentOu);
            var openDay = await _businessDayManager.GetOpenDayAsync(organizationUnitId);

            if (openDay == null)
            {
                return null;
            }

            var dto = ObjectMapper.Map<BusinessDay, BusinessDayDto>(openDay);
            await PopulateUserNamesAsync(new List<BusinessDayDto> { dto });
            return dto;
        }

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
            await PopulateUserNamesAsync(dtos);
            return new PagedResultDto<BusinessDayDto>(totalCount, dtos);
        }

        [Authorize(Policy = SharedPermissions.BusinessDay.Open)]
        [SyncCommand("OpenBusinessDay", "BusinessDay", AggregateIdFromResult = true)]
        public async Task<BusinessDayDto> OpenAsync()
        {
            var organizationUnitId = OrganizationUnitContextGuard.GetRequiredCurrentOrganizationUnitId(_currentOu);

            var day = await _businessDayManager.OpenDayAsync(organizationUnitId, CurrentUser.GetId(), Restaurant.Shared.Sync.ReplayContext.GetOperationTime(Clock));
            var dto = ObjectMapper.Map<BusinessDay, BusinessDayDto>(day);
            await PopulateUserNamesAsync(new List<BusinessDayDto> { dto });
            return dto;
        }

        [Authorize(Policy = SharedPermissions.BusinessDay.Close)]
        [SyncCommand("CloseBusinessDay", "BusinessDay", AggregateIdFromResult = true, CreatesAggregate = false)]
        public async Task<BusinessDayDto> CloseAsync()
        {
            var organizationUnitId = OrganizationUnitContextGuard.GetRequiredCurrentOrganizationUnitId(_currentOu);

            // Açık siparişler varsa gün sonu alınamaz. Bu kontrol, Order modülünün bir özelliği olduğundan, cross-module çağrı yapılır.
            // Bu kontrol, Order modülünün yüklü olduğu durumlarda geçerlidir. Eğer Order modülü yüklü değilse, bu kontrol atlanır.
            if (await FeatureChecker.IsEnabledAsync(OrderFeatures.GroupName))
            {
                var openOrderCount = await _openOrderCountProvider.GetOpenOrderCountAsync(organizationUnitId);
                if (openOrderCount > 0)
                {
                    throw new BusinessException(SharedErrorCodes.BusinessDayHasOpenOrders)
                        .WithData("OpenOrderCount", openOrderCount);
                }
            }

            // Açık kasa oturumu varken gün sonu alınamaz.
            var openCashSessions = await _cashSessionManager.GetOpenSessionsForBranchAsync(organizationUnitId);
            if (openCashSessions.Count > 0)
            {
                throw new BusinessException(SharedErrorCodes.BusinessDayHasOpenCashSessions)
                    .WithData("OpenCashSessionCount", openCashSessions.Count);
            }

            var day = await _businessDayManager.CloseDayAsync(organizationUnitId, CurrentUser.GetId(), Restaurant.Shared.Sync.ReplayContext.GetOperationTime(Clock));

            await _dayEndReportGenerator.GenerateForClosedDayAsync(day, CurrentUser.GetId());

            var dto = ObjectMapper.Map<BusinessDay, BusinessDayDto>(day);
            await PopulateUserNamesAsync(new List<BusinessDayDto> { dto });
            return dto;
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

        private async Task PopulateUserNamesAsync(List<BusinessDayDto> dtos)
        {
            var userIds = dtos
                .Select(d => (Guid?)d.OpenedByUserId)
                .Concat(dtos.Select(d => d.ClosedByUserId))
                .Where(id => id.HasValue)
                .Select(id => id!.Value)
                .Distinct()
                .ToList();

            if (userIds.Count == 0)
            {
                return;
            }

            var users = await _userRepository.GetListAsync(u => userIds.Contains(u.Id));
            // Adı girilmemiş kullanıcıda "Ad Soyad" tek bir boşluğa düşer; o durumda kullanıcı adını göster
            // (CashSessionAppService ile aynı kural).
            var userNameById = users.ToDictionary(u => u.Id, u => u.Name is { Length: > 0 } ? $"{u.Name} {u.Surname}".Trim() : u.UserName);

            foreach (var dto in dtos)
            {
                dto.OpenedByUserName = userNameById.GetValueOrDefault(dto.OpenedByUserId);
                if (dto.ClosedByUserId.HasValue)
                {
                    dto.ClosedByUserName = userNameById.GetValueOrDefault(dto.ClosedByUserId.Value);
                }
            }
        }
    }
}
