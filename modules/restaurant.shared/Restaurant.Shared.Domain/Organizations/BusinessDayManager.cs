using Restaurant.Shared.Entities;
using Restaurant.Shared.Enums;
using System;
using System.Threading.Tasks;
using Volo.Abp;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Domain.Services;

namespace Restaurant.Shared.Organizations
{
    /// <summary>
    /// bkz. REST-215 - iş günü açma/kapama ve şube bazlı gün başlangıç saati ayarının tek
    /// yazma/okuma yolu. BranchOperationStateManager (REST-207) ile AYNI mimari desende: saf domain
    /// katmanı, yalnızca doğrudan BusinessDayAppService tarafından çağrılır - açık adisyon kontrolü
    /// gibi cross-module doğrulamalar (Order modülüne bağımlılık gerektirdiğinden) burada DEĞİL,
    /// AppService katmanında yapılır (bkz. StockCountAppService.StartAsync ile AYNI gerekçe).
    /// </summary>
    public class BusinessDayManager : DomainService, IBusinessDayGuard
    {
        private readonly IRepository<BusinessDay, Guid> _businessDayRepository;
        private readonly IRepository<BranchDaySettings, Guid> _settingsRepository;

        public BusinessDayManager(
            IRepository<BusinessDay, Guid> businessDayRepository,
            IRepository<BranchDaySettings, Guid> settingsRepository)
        {
            _businessDayRepository = businessDayRepository;
            _settingsRepository = settingsRepository;
        }

        public virtual async Task<bool> IsDayOpenAsync(Guid organizationUnitId)
        {
            var openDay = await GetOpenDayAsync(organizationUnitId);
            return openDay != null;
        }

        public virtual async Task EnsureDayOpenAsync(Guid organizationUnitId)
        {
            var openDay = await GetOpenDayAsync(organizationUnitId);

            if (openDay == null)
            {
                throw new BusinessException(SharedErrorCodes.BusinessDayNotOpen)
                    .WithData("OrganizationUnitId", organizationUnitId);
            }
        }

        public virtual Task<BusinessDay?> GetOpenDayAsync(Guid organizationUnitId)
        {
            return _businessDayRepository.FirstOrDefaultAsync(
                d => d.OrganizationUnitId == organizationUnitId && d.Status == BusinessDayStatus.Open);
        }

        public virtual async Task<int> GetDayStartHourAsync(Guid organizationUnitId)
        {
            var settings = await _settingsRepository.FindAsync(organizationUnitId);
            return settings?.DayStartHour ?? BranchDaySettings.DefaultDayStartHour;
        }

        public virtual async Task<BranchDaySettings> UpdateDayStartHourAsync(Guid organizationUnitId, int dayStartHour)
        {
            var settings = await _settingsRepository.FindAsync(organizationUnitId);

            if (settings == null)
            {
                settings = new BranchDaySettings(organizationUnitId, dayStartHour);
                await _settingsRepository.InsertAsync(settings, autoSave: true);
                return settings;
            }

            settings.SetDayStartHour(dayStartHour);
            await _settingsRepository.UpdateAsync(settings, autoSave: true);
            return settings;
        }

        /// <summary>
        /// Verilen zaman damgasının, o şubenin DayStartHour ayarına göre hangi iş gününe düştüğünü
        /// hesaplar (ör. gün başlangıcı 06:00 iken 01:30, bir önceki takvim gününün iş günüdür).
        /// </summary>
        public virtual async Task<DateOnly> ComputeBusinessDateAsync(Guid organizationUnitId, DateTime at)
        {
            var dayStartHour = await GetDayStartHourAsync(organizationUnitId);
            return at.TimeOfDay < TimeSpan.FromHours(dayStartHour)
                ? DateOnly.FromDateTime(at.AddDays(-1))
                : DateOnly.FromDateTime(at);
        }

        /// <summary>
        /// bkz. REST-215 kabul kriteri - açık adisyon/kasa oturumu kontrolü (cross-module) BURADA
        /// DEĞİL, BusinessDayAppService.CloseAsync'te yapılır; bu metot yalnızca yapısal geçişi
        /// (Open var mı, Close() geçerli mi) uygular.
        /// </summary>
        public virtual async Task<BusinessDay> OpenDayAsync(Guid organizationUnitId, Guid openedByUserId, DateTime now)
        {
            var existingOpenDay = await GetOpenDayAsync(organizationUnitId);

            if (existingOpenDay != null)
            {
                throw new BusinessException(SharedErrorCodes.BusinessDayPreviousDayNotClosed)
                    .WithData("OrganizationUnitId", organizationUnitId)
                    .WithData("OpenBusinessDate", existingOpenDay.BusinessDate);
            }

            var businessDate = await ComputeBusinessDateAsync(organizationUnitId, now);

            var businessDay = new BusinessDay(GuidGenerator.Create(), organizationUnitId, businessDate, now, openedByUserId);
            await _businessDayRepository.InsertAsync(businessDay, autoSave: true);
            return businessDay;
        }

        public virtual async Task<BusinessDay> CloseDayAsync(Guid organizationUnitId, Guid closedByUserId, DateTime now)
        {
            var openDay = await GetOpenDayAsync(organizationUnitId);

            if (openDay == null)
            {
                throw new BusinessException(SharedErrorCodes.BusinessDayNotOpen)
                    .WithData("OrganizationUnitId", organizationUnitId);
            }

            openDay.Close(now, closedByUserId);
            await _businessDayRepository.UpdateAsync(openDay, autoSave: true);
            return openDay;
        }
    }
}
