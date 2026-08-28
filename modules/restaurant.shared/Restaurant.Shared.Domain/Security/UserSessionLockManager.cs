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
    /// bkz. REST-231 - UserSessionLock'un tek yazma/okuma yolu. PIN doğrulaması bilinçli olarak
    /// <see cref="UserPinManager"/>'a delege edilir - (userId, pin) imzası sabit kalır (bkz. Jira
    /// kararı, B senaryosuna - paylaşılan terminal - geçişte yeniden yazılmaması için).
    ///
    /// bkz. REST-234 - her kilitleme/açma/başarısız PIN denemesi <see cref="SessionLockAuditLog"/>'a
    /// yazılır. IP adresi parametre olarak akar (Domain katmanı bilinçli olarak ASP.NET Core'a
    /// bağımlı DEĞİL - HttpContext'e erişimi olan çağıran, ör. AppService, sağlar).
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
        /// bkz. REST-231 - "Çıkış kilit bırakmaz": logout (cookie OnSigningOut) burayı çağırır.
        /// PIN dışında, doğrulama gerektirmeyen koşulsuz açma - yalnızca framework'ün kendi
        /// oturum sonlandırma akışından çağrılmalıdır.
        /// </summary>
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

        /// <summary>bkz. REST-231 - PIN ile açma. N başarısız denemeden sonra PIN yolu kapanır; kullanıcı tam girişe düşer.</summary>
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

                // bkz. REST-233 - kilit ekranında "N hakkınız kaldı" gösterimi için.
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
