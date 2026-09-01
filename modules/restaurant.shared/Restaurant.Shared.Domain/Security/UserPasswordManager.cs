using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Identity;
using Restaurant.Shared.Entities;
using Restaurant.Shared.Enums;
using Volo.Abp;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Domain.Services;
using Volo.Abp.Identity;

namespace Restaurant.Shared.Security
{
    /// <summary>
    /// Kullanıcı parolalarını değiştirmek ve parola değişikliklerini denetim kaydına almak için bir hizmettir.
    /// Yönetici tarafından parola sıfırlama ve kullanıcı tarafından kendi parolasını değiştirme senaryolarını kapsar.
    /// </summary>
    public class UserPasswordManager : DomainService
    {
        private readonly IdentityUserManager _userManager;
        private readonly IRepository<UserSecurityAuditLog, Guid> _auditLogRepository;

        public UserPasswordManager(
            IdentityUserManager userManager,
            IRepository<UserSecurityAuditLog, Guid> auditLogRepository)
        {
            _userManager = userManager;
            _auditLogRepository = auditLogRepository;
        }

        /// <summary>
        /// Yönetici tarafından bir kullanıcının parolasını sıfırlamak için kullanılır.
        /// </summary>
        public virtual async Task ResetPasswordAsync(
            Guid targetUserId,
            string newPassword,
            Guid actorUserId,
            string? ipAddress = null)
        {
            if (targetUserId == actorUserId)
            {
                // Kendi parolasını bu uçtan değiştirmek, mevcut parola doğrulamasını atlatmak
                // demektir - ele geçirilmiş bir oturum parolayı sessizce değiştirebilirdi.
                throw new BusinessException(SharedErrorCodes.UserPasswordCannotResetSelf);
            }

            var user = await _userManager.GetByIdAsync(targetUserId);

            // Parola doğrulayıcıları (IdentityOptions.Password) tarafından belirlenen kurallara göre yeni parolanın geçerli olup olmadığını kontrol eder.
            await ValidatePasswordAsync(user, newPassword);

            (await _userManager.RemovePasswordAsync(user)).CheckErrors();
            (await _userManager.AddPasswordAsync(user, newPassword)).CheckErrors();

            user.SetLastPasswordChangeTime(Clock.Now);
            (await _userManager.UpdateAsync(user)).CheckErrors();

            await LogAsync(actorUserId, targetUserId, UserSecurityEventType.PasswordResetByAdmin, ipAddress);
        }

        /// <summary>
        /// Kullanıcı için ilk parolayı ayarlamak için kullanılır. Bu, kullanıcı kaydı sırasında veya yönetici tarafından kullanıcı oluşturulduğunda çağrılabilir.
        /// </summary>
        public virtual async Task SetInitialPasswordAsync(
            Guid userId,
            string newPassword,
            string? ipAddress = null)
        {
            var user = await _userManager.GetByIdAsync(userId);

            await ValidatePasswordAsync(user, newPassword);

            if (await _userManager.HasPasswordAsync(user))
            {
                (await _userManager.RemovePasswordAsync(user)).CheckErrors();
            }

            (await _userManager.AddPasswordAsync(user, newPassword)).CheckErrors();

            user.SetLastPasswordChangeTime(Clock.Now);
            (await _userManager.UpdateAsync(user)).CheckErrors();

            await LogAsync(userId, userId, UserSecurityEventType.PasswordSetDuringOnboarding, ipAddress);
        }

        /// <summary>
        /// Parola değişikliklerini denetim kaydına almak için kullanılır.
        /// </summary>
        public virtual Task LogPasswordChangedBySelfAsync(Guid userId, string? ipAddress = null)
        {
            return LogAsync(userId, userId, UserSecurityEventType.PasswordChangedBySelf, ipAddress);
        }

        /// <summary>
        /// IdentityUserManager tarafından sağlanan parola doğrulayıcıları kullanarak yeni parolanın geçerliliğini kontrol eder.
        /// </summary>
        private async Task ValidatePasswordAsync(IdentityUser user, string newPassword)
        {
            var errors = new List<IdentityError>();

            foreach (var validator in _userManager.PasswordValidators)
            {
                var result = await validator.ValidateAsync(_userManager, user, newPassword);
                if (!result.Succeeded)
                {
                    errors.AddRange(result.Errors);
                }
            }

            if (errors.Count > 0)
            {
                IdentityResult.Failed(errors.ToArray()).CheckErrors();
            }
        }

        private async Task LogAsync(
            Guid actorUserId,
            Guid targetUserId,
            UserSecurityEventType eventType,
            string? ipAddress)
        {
            var log = new UserSecurityAuditLog(
                GuidGenerator.Create(),
                actorUserId,
                targetUserId,
                eventType,
                ipAddress);

            await _auditLogRepository.InsertAsync(log, autoSave: true);
        }
    }
}
