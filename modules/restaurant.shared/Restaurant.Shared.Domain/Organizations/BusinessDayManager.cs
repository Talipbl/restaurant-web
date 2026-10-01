using Restaurant.Shared.Authority;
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
    /// İş günü yönetimi ve doğrulama işlemlerini sağlayan servis. Bu servis, bir organizasyon biriminin iş gününün açık olup olmadığını kontrol etme, iş gününü açma ve kapatma gibi işlemleri gerçekleştirir.
    /// </summary>
    public class BusinessDayManager : DomainService, IBusinessDayGuard
    {
        private readonly IRepository<BusinessDay, Guid> _businessDayRepository;
        private readonly IRepository<BranchDaySettings, Guid> _settingsRepository;
        private readonly BranchOwnedWriteGuard _writeGuard;
        private readonly IBusinessDayOpeningPolicy _openingPolicy;

        public BusinessDayManager(
            IRepository<BusinessDay, Guid> businessDayRepository,
            IRepository<BranchDaySettings, Guid> settingsRepository,
            BranchOwnedWriteGuard writeGuard,
            IBusinessDayOpeningPolicy openingPolicy)
        {
            _businessDayRepository = businessDayRepository;
            _settingsRepository = settingsRepository;
            _writeGuard = writeGuard;
            _openingPolicy = openingPolicy;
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
        /// Verilen organizasyon birimi için yeni bir iş günü açar. Eğer zaten açık bir iş günü varsa, bir BusinessException fırlatır.
        /// </summary>
        /// <exception cref="BusinessException">Zaten açık bir iş günü varsa fırlatılır.</exception>
        public virtual async Task<BusinessDay> OpenDayAsync(Guid organizationUnitId, Guid openedByUserId, DateTime now)
        {
            var existingOpenDay = await GetOpenDayAsync(organizationUnitId);

            if (existingOpenDay != null)
            {
                throw new BusinessException(SharedErrorCodes.BusinessDayPreviousDayNotClosed)
                    .WithData("OrganizationUnitId", organizationUnitId)
                    .WithData("OpenBusinessDate", existingOpenDay.BusinessDate);
            }

            await _openingPolicy.EnsureCanOpenAsync(organizationUnitId);

            // Çevrimdışı açılan gün buluta günler sonra ulaştığında merkez kendi gün sınırına
            // göre yeniden hesaplamaz; kutunun kalıcılaştırdığı iş tarihi aynen korunur.
            var businessDate = TryGetReplayBusinessDate(out var replayBusinessDate)
                ? replayBusinessDate
                : await ComputeBusinessDateAsync(organizationUnitId, now);

            var businessDay = new BusinessDay(Sync.ReplayContext.Operation?.AggregateId ?? GuidGenerator.Create(), organizationUnitId, businessDate, now, openedByUserId);
            if (Sync.ReplayContext.Operation != null) businessDay.CreationTime = now;

            // bkz. REST-295 - günü açan otorite sahibi olur; kutuda açılan gün buluttan kapatılamaz.
            await _writeGuard.AcquireIfBranchAuthorityAsync(businessDay, organizationUnitId, now);

            await _businessDayRepository.InsertAsync(businessDay, autoSave: true);
            return businessDay;
        }

        private static bool TryGetReplayBusinessDate(out DateOnly businessDate)
        {
            businessDate = default;
            var source = Sync.ReplayContext.Operation?.SourceResult;
            if (source is not { ValueKind: System.Text.Json.JsonValueKind.Object }
                || !source.Value.TryGetProperty("businessDate", out var value)
                || value.ValueKind != System.Text.Json.JsonValueKind.String)
            {
                return false;
            }

            return DateOnly.TryParseExact(
                value.GetString(),
                "yyyy-MM-dd",
                System.Globalization.CultureInfo.InvariantCulture,
                System.Globalization.DateTimeStyles.None,
                out businessDate);
        }

        public virtual async Task<BusinessDay> CloseDayAsync(Guid organizationUnitId, Guid closedByUserId, DateTime now)
        {
            var openDay = await GetOpenDayAsync(organizationUnitId);

            if (openDay == null)
            {
                throw new BusinessException(SharedErrorCodes.BusinessDayNotOpen)
                    .WithData("OrganizationUnitId", organizationUnitId);
            }

            if (Sync.ReplayContext.Operation is { } replay && replay.AggregateId != openDay.Id)
                throw new InvalidOperationException("Replay iş günü kimliği uyuşmuyor.");
            await _writeGuard.EnsureCanWriteAsync(openDay, openDay.Id, openDay.OrganizationUnitId);

            openDay.Close(now, closedByUserId);
            await _businessDayRepository.UpdateAsync(openDay, autoSave: true);
            return openDay;
        }

        /// <summary>
        /// bkz. REST-295 - kapanmış günün sahipliğini buluta geri bırakır. HTTP yüzeyine açılmaz:
        /// senkron uygulayıcısı, kapanış replay'iyle AYNI Unit of Work içinde çağırır. Ayrı bir
        /// işlemde çağrılsaydı, sahiplik bırakılmış ama kapanış henüz buluta ulaşmamış bir aralık
        /// doğar ve merkez eksik veriyle düzeltme yapabilirdi.
        /// </summary>
        public virtual async Task<BusinessDay> ReleaseOwnershipAfterSuccessfulSyncAsync(
            BusinessDay businessDay,
            Guid ownerOrganizationUnitId,
            long expectedOwnershipVersion,
            DateTime releasedAt)
        {
            businessDay.ReleaseOwnershipAfterSuccessfulSync(ownerOrganizationUnitId, expectedOwnershipVersion, releasedAt);
            return await _businessDayRepository.UpdateAsync(businessDay, autoSave: false);
        }
    }
}
