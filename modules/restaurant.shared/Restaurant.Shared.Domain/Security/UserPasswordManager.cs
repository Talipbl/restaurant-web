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
    /// Yönetici tarafından parola sıfırlamanın tek yazma yolu ve parola olaylarının denetim
    /// kaydının tek yazma yolu. UserPinManager (REST-230) İLE AYNI mimari desende: hash'leme
    /// kendi şemamızla DEĞİL, ASP.NET Core Identity'nin (IdentityUserManager) kendi altyapısı
    /// üzerinden yapılır.
    ///
    /// Kullanıcının KENDİ parolasını değiştirmesi bilinçli olarak burada DEĞİL - o akış ABP'nin
    /// hazır <c>IProfileAppService.ChangePasswordAsync</c> ucunda kalır (mevcut parola doğrulaması,
    /// dış sağlayıcı kontrolü ve parola politikası zaten orada doğru işliyor). Bu sınıf o akış
    /// için yalnızca denetim kaydını yazar (bkz. <see cref="LogPasswordChangedBySelfAsync"/>).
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
        /// Mevcut parolayı SORMADAN yeni parolayı belirler. Yetki ve şube kapsamı kontrolü BURADA
        /// DEĞİL, çağıran AppService'tedir (bkz. SessionLockAuditLogAppService İLE AYNI ayrım).
        ///
        /// Parola politikası (uzunluk/karmaşıklık) ABP'nin <c>Abp.Identity.Password.*</c>
        /// ayarlarından UserManager tarafından uygulanır - burada tekrar doğrulanmaz.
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

            // ÖNCE doğrula, SONRA yaz. ABP'nin kendi IdentityUserAppService.UpdateAsync'i bu ön
            // doğrulamayı YAPMAZ ve doğrudan RemovePassword + AddPassword çiftini çağırır; o çift
            // atomik DEĞİLDİR - politikayı ihlal eden bir parola verildiğinde ilki kalıcı olur,
            // ikincisi patlar ve kullanıcı PAROLASIZ kalır. Bu davranış testle doğrulandı (bkz.
            // UserPasswordManager_Tests.ResetPasswordAsync_Should_Not_Leave_The_User_Without_A_Password_When_Rejected).
            //
            // GeneratePasswordResetToken + ResetPassword yolu da atomiktir ama bir token
            // sağlayıcısının kayıtlı olmasını ŞART koşar (host yapılandırmasına bağımlılık) -
            // bu yüzden tercih edilmedi.
            await ValidatePasswordAsync(user, newPassword);

            (await _userManager.RemovePasswordAsync(user)).CheckErrors();
            (await _userManager.AddPasswordAsync(user, newPassword)).CheckErrors();

            // Her iki çağrı da SecurityStamp'i döndürür (UpdatePasswordHash ->
            // UpdateSecurityStampInternal); dinamik claim'ler açık olduğundan (bkz.
            // WebModule.ConfigureAuthentication, IsDynamicClaimsEnabled) bu, hedef kullanıcının
            // diğer oturumlarının düşmesi için yeterlidir - ayrı bir UpdateSecurityStampAsync
            // çağrısı gereksiz ikinci bir yazma olurdu.
            user.SetLastPasswordChangeTime(Clock.Now);
            (await _userManager.UpdateAsync(user)).CheckErrors();

            await LogAsync(actorUserId, targetUserId, UserSecurityEventType.PasswordResetByAdmin, ipAddress);
        }

        /// <summary>
        /// bkz. REST-270 - kullanıcının ilk kurulum wizard'ında KENDİ parolasını belirlemesi.
        ///
        /// <see cref="ResetPasswordAsync"/>'ten AYRI bir metot çünkü orası bilinçli olarak
        /// "kendi parolanı bu uçtan değiştiremezsin" diyor - ele geçirilmiş bir oturumun mevcut
        /// parola doğrulamasını atlatmasını engellemek için. Burada o gerekçe geçerli değil:
        /// kullanıcının bileceği bir parola HENÜZ YOK, yetki davet linkiyle açılmış kısıtlı
        /// oturumdan geliyor ve o oturum wizard dışına çıkamıyor (REST-269).
        ///
        /// Jira'da "GeneratePasswordResetTokenAsync + ResetPasswordAsync" yazıyordu; o yol bir
        /// token sağlayıcısının kayıtlı olmasını ŞART koşuyor (host yapılandırmasına bağımlılık)
        /// ve bu proje bilinçli olarak ondan kaçınmış. Bunun yerine ResetPasswordAsync ile AYNI
        /// "önce doğrula, sonra yaz" deseni kullanılıyor - zayıf bir parola geldiğinde
        /// kullanıcının PAROLASIZ kalmasını önleyen kritik ayrıntı budur.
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
        /// ABP'nin kendi self-servis parola değiştirme akışı BAŞARILI olduktan sonra çağrılır.
        /// Parolayı DEĞİŞTİRMEZ - yalnızca denetim kaydını yazar.
        /// </summary>
        public virtual Task LogPasswordChangedBySelfAsync(Guid userId, string? ipAddress = null)
        {
            return LogAsync(userId, userId, UserSecurityEventType.PasswordChangedBySelf, ipAddress);
        }

        /// <summary>
        /// UserManager&lt;TUser&gt;.ValidatePasswordAsync'in yaptığının aynısı (kayıtlı TÜM parola
        /// doğrulayıcılarını çalıştırıp hataları BİRLEŞTİRİR) - o metot protected olduğundan
        /// buradan çağrılamıyor. Hataların birleştirilmesi bilinçlidir: kullanıcı "en az 6 karakter"
        /// ile "en az bir rakam" kurallarını ayrı ayrı denemek zorunda kalmamalı.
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
