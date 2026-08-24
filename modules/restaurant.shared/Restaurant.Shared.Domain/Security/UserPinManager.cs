using System;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Identity;
using Restaurant.Shared.Entities;
using Volo.Abp;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Domain.Services;
using Volo.Abp.Identity;

namespace Restaurant.Shared.Security
{
    /// <summary>
    /// bkz. REST-230 - UserPin'in tek yazma/okuma yolu. Hash'leme ABP'nin
    /// IPasswordHasher&lt;IdentityUser&gt; altyapısı üzerinden yapılır - kendi hash şemamız yazılmaz.
    ///
    /// Kilitleme EŞİĞİ (kaç başarısız denemeden sonra oturum kilitlenir) bu story'nin kapsamı
    /// DIŞINDA - REST-231'in kararı. Burada yalnızca sayaç/hash altyapısı sağlanır.
    /// </summary>
    public class UserPinManager : DomainService
    {
        private static readonly Regex PinFormatRegex = new("^[0-9]{4}$", RegexOptions.Compiled);

        /// <summary>
        /// IPasswordHasher&lt;IdentityUser&gt; imzası bir IdentityUser bekler ama ASP.NET Core Identity'nin
        /// varsayılan PasswordHasher'ı bu nesnenin içeriğine hiç dokunmaz (salt yalnızca hash'in
        /// içine gömülür) - bu yüzden tek, paylaşılan bir sahte örnek yeterli; gerçek bir DB kaydı DEĞİLDİR.
        /// </summary>
        private static readonly IdentityUser HasherContext = new(Guid.Empty, "pin-hasher", "pin-hasher@local");

        private readonly IRepository<UserPin, Guid> _repository;
        private readonly IPasswordHasher<IdentityUser> _passwordHasher;

        public UserPinManager(IRepository<UserPin, Guid> repository, IPasswordHasher<IdentityUser> passwordHasher)
        {
            _repository = repository;
            _passwordHasher = passwordHasher;
        }

        public virtual async Task<bool> HasPinAsync(Guid userId)
        {
            return await _repository.FindAsync(userId) != null;
        }

        /// <summary>bkz. REST-231 - oturum kilidinin PIN denemesi eşiğini değerlendirmesi için.</summary>
        public virtual async Task<int> GetFailedAttemptCountAsync(Guid userId)
        {
            var userPin = await _repository.FindAsync(userId);
            return userPin?.FailedAttemptCount ?? 0;
        }

        public virtual async Task SetInitialPinAsync(Guid userId, string pin)
        {
            EnsureValidFormat(pin);

            var existing = await _repository.FindAsync(userId);
            if (existing != null)
            {
                throw new BusinessException(SharedErrorCodes.UserPinAlreadySet);
            }

            var userPin = new UserPin(userId, HashPin(pin), Clock.Now);
            await _repository.InsertAsync(userPin, autoSave: true);
        }

        public virtual async Task ChangePinAsync(Guid userId, string currentPin, string newPin)
        {
            EnsureValidFormat(newPin);

            var userPin = await _repository.FindAsync(userId);
            if (userPin == null)
            {
                throw new BusinessException(SharedErrorCodes.UserPinNotSet);
            }

            if (!VerifyHash(userPin.PinHash, currentPin))
            {
                userPin.RecordFailedAttempt(Clock.Now);
                await _repository.UpdateAsync(userPin, autoSave: true);

                throw new BusinessException(SharedErrorCodes.UserPinInvalidCurrent);
            }

            userPin.ChangeHash(HashPin(newPin), Clock.Now);
            await _repository.UpdateAsync(userPin, autoSave: true);
        }

        /// <summary>
        /// bkz. REST-233 - "PIN'imi unuttum" akışı: kullanıcı tam giriş (kullanıcı adı + parola)
        /// yaptıktan sonra, mevcut PIN'i BİLMEDEN yeni PIN belirleyebilir. Mevcut PIN kontrolü
        /// BİLİNÇLİ olarak yok - REST-230'un kararı: parola ile giriş zaten yeterince güçlü bir
        /// doğrulama, ayrı bir zaman/tazelik kontrolüne gerek yok. Yalnızca [Authorize] (çağıran
        /// AppService'te) yeterli koruma. PIN yoksa da (ör. hiç belirlenmemiş) çalışır.
        /// </summary>
        public virtual async Task ResetPinAsync(Guid userId, string newPin)
        {
            EnsureValidFormat(newPin);

            var userPin = await _repository.FindAsync(userId);
            if (userPin == null)
            {
                userPin = new UserPin(userId, HashPin(newPin), Clock.Now);
                await _repository.InsertAsync(userPin, autoSave: true);
                return;
            }

            userPin.ChangeHash(HashPin(newPin), Clock.Now);
            await _repository.UpdateAsync(userPin, autoSave: true);
        }

        /// <summary>bkz. REST-231 - oturum kilidini PIN ile açma burayı tüketecek.</summary>
        public virtual async Task<bool> VerifyPinAsync(Guid userId, string pin)
        {
            var userPin = await _repository.FindAsync(userId);
            if (userPin == null)
            {
                return false;
            }

            var isValid = !string.IsNullOrEmpty(pin)
                && PinFormatRegex.IsMatch(pin)
                && VerifyHash(userPin.PinHash, pin);

            if (isValid)
            {
                userPin.ResetFailedAttempts();
            }
            else
            {
                userPin.RecordFailedAttempt(Clock.Now);
            }

            await _repository.UpdateAsync(userPin, autoSave: true);
            return isValid;
        }

        private static void EnsureValidFormat(string pin)
        {
            if (string.IsNullOrEmpty(pin) || !PinFormatRegex.IsMatch(pin))
            {
                throw new BusinessException(SharedErrorCodes.UserPinInvalidFormat);
            }
        }

        private string HashPin(string pin)
        {
            return _passwordHasher.HashPassword(HasherContext, pin);
        }

        private bool VerifyHash(string pinHash, string pin)
        {
            var result = _passwordHasher.VerifyHashedPassword(HasherContext, pinHash, pin);
            return result != PasswordVerificationResult.Failed;
        }
    }
}
