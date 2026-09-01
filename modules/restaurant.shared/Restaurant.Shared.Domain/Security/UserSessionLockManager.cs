using System;
using System.Threading.Tasks;
using Restaurant.Shared.Data;
using Restaurant.Shared.Entities;
using Restaurant.Shared.Enums;
using Restaurant.Shared.Settings;
using Volo.Abp;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Domain.Services;
using Volo.Abp.Settings;

namespace Restaurant.Shared.Security
{
    /// <summary>
    /// Session kilitleme ve açma işlemlerini yöneten servis. Kullanıcı oturumunun kilitli olup olmadığını kontrol eder, kilitleme ve açma işlemlerini gerçekleştirir, ayrıca PIN doğrulaması ile açma işlemlerini yönetir.
    /// </summary>
    public class UserSessionLockManager : DomainService
    {
        private readonly IRepository<UserSessionLock, Guid> _repository;
        private readonly IRepository<SessionLockAuditLog, Guid> _auditLogRepository;
        private readonly UserPinManager _userPinManager;
        private readonly ISettingProvider _settingProvider;
        private readonly ICurrentOrganizationUnit _currentOu;

        public UserSessionLockManager(
            IRepository<UserSessionLock, Guid> repository,
            IRepository<SessionLockAuditLog, Guid> auditLogRepository,
            UserPinManager userPinManager,
            ISettingProvider settingProvider,
            ICurrentOrganizationUnit currentOu)
        {
            _repository = repository;
            _auditLogRepository = auditLogRepository;
            _userPinManager = userPinManager;
            _settingProvider = settingProvider;
            _currentOu = currentOu;
        }

        public virtual async Task<bool> IsLockedAsync(Guid userId)
        {
            var state = await _repository.FindAsync(userId);
            return state?.IsLocked ?? false;
        }

        public virtual async Task LockAsync(Guid userId, string? ipAddress = null)
        {
            var state = await _repository.FindAsync(userId);

            if (state == null)
            {
                state = new UserSessionLock(userId);
                state.Lock(Clock.Now);

                await _repository.InsertAsync(state, autoSave: true);
            }
            else
            {
                state.Lock(Clock.Now);
                await _repository.UpdateAsync(state, autoSave: true);
            }

            await LogEventAsync(userId, SessionLockEventType.Locked, ipAddress);
        }

        /// <summary>
        /// Kullanıcının oturum kilidini açar. Bu işlem, kullanıcının oturumunun kilitli olup olmadığını kontrol eder ve kilitli ise oturumu açar. Ayrıca, oturum açma işlemi sırasında bir denetim kaydı oluşturur.
        /// </summary>
        /// <remarks>
        /// <b>Bu yöntem, yalnızca framework'ün kendi oturum sonlandırma akışından çağrılmalıdır. PIN doğrulaması gerektirmeyen koşulsuz bir açma işlemi sağlar. Kullanıcının oturumu kilitli değilse, işlem yapılmaz.</b>
        /// </remarks>
        public virtual async Task UnlockAsync(Guid userId, string? ipAddress = null)
        {
            var state = await _repository.FindAsync(userId);
            if (state is not { IsLocked: true })
            {
                return;
            }

            state.Unlock();
            await _repository.UpdateAsync(state, autoSave: true);

            await LogEventAsync(userId, SessionLockEventType.Unlocked, ipAddress);
        }

        /// <summary>
        /// Kullanıcının oturum kilidini PIN doğrulaması ile açar. Bu işlem, kullanıcının oturumunun kilitli olup olmadığını kontrol eder, PIN doğrulamasını gerçekleştirir ve kilidi açar. Ayrıca, başarısız PIN denemeleri ve kilit açma işlemleri için denetim kayıtları oluşturur. Kullanıcı oturum açma ekranına yönlendirilir.
        /// </summary>
        public virtual async Task UnlockWithPinAsync(Guid userId, string pin, string? ipAddress = null)
        {
            var state = await _repository.FindAsync(userId);
            if (state is not { IsLocked: true })
            {
                throw new BusinessException(SharedErrorCodes.SessionNotLocked);
            }

            var maxAttempts = await _settingProvider.GetAsync<int>(SharedSettings.MaxPinUnlockAttempts);
            var failedAttemptCount = await _userPinManager.GetFailedAttemptCountAsync(userId);

            if (failedAttemptCount >= maxAttempts)
            {
                throw new BusinessException(SharedErrorCodes.SessionPinAttemptsExceeded)
                    .WithData("MaxAttempts", maxAttempts);
            }

            var isValid = await _userPinManager.VerifyPinAsync(userId, pin);
            if (!isValid)
            {
                await LogEventAsync(userId, SessionLockEventType.FailedPinAttempt, ipAddress);

                var failedAttemptCountAfter = await _userPinManager.GetFailedAttemptCountAsync(userId);
                var remainingAttempts = Math.Max(maxAttempts - failedAttemptCountAfter, 0);

                throw new BusinessException(SharedErrorCodes.SessionInvalidPin)
                    .WithData("RemainingAttempts", remainingAttempts)
                    .WithData("MaxAttempts", maxAttempts);
            }

            state.Unlock();
            await _repository.UpdateAsync(state, autoSave: true);

            await LogEventAsync(userId, SessionLockEventType.Unlocked, ipAddress);
        }

        private async Task LogEventAsync(Guid userId, SessionLockEventType eventType, string? ipAddress)
        {
            var log = new SessionLockAuditLog(GuidGenerator.Create(), userId, _currentOu.Id, eventType, ipAddress);
            await _auditLogRepository.InsertAsync(log, autoSave: true);
        }
    }
}
