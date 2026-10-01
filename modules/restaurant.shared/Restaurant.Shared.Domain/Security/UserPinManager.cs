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
    /// Kullanıcı PIN'lerini yönetir. PIN'ler yalnızca 4 haneli sayılardır ve güvenlik nedeniyle hash'lenir.
    /// </summary>
    public class UserPinManager : DomainService
    {
        private static readonly Regex PinFormatRegex = new("^[0-9]{4}$", RegexOptions.Compiled);

        // Salt okunur IdentityUser örneği, PIN hash'leme ve doğrulama işlemlerinde kullanılmak üzere oluşturulmuştur. Bu kullanıcı, gerçek bir kullanıcıyı temsil etmez ve yalnızca hash işlemleri için bir bağlam sağlar.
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

        /// <summary>
        /// Kullanıcının başarısız PIN deneme sayısını döndürür. Bu sayı, kullanıcı PIN doğrulama işlemlerinde başarısız olduğunda artar ve başarılı bir doğrulama ile sıfırlanır.
        /// </summary>
        public virtual async Task<int> GetFailedAttemptCountAsync(Guid userId)
        {
            var userPin = await _repository.FindAsync(userId);
            return userPin?.FailedAttemptCount ?? 0;
        }

        /// <summary>
        /// Kullanıcıya ilk kez PIN belirlemesini sağlar. Eğer kullanıcı zaten bir PIN belirlemişse, bir BusinessException fırlatır.
        /// </summary>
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

        /// <summary>
        /// Kullanıcının mevcut PIN'ini doğruladıktan sonra yeni bir PIN belirlemesini sağlar. Eğer mevcut PIN yanlışsa, başarısız deneme sayısını artırır ve bir BusinessException fırlatır.
        /// </summary>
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
        /// Kullanıcının mevcut PIN'ini doğrulamadan yeni bir PIN belirlemesini sağlar. Bu yöntem, kullanıcı PIN'ini unuttuğunda veya sıfırlamak istediğinde kullanılabilir.
        /// </summary>
        /// <remarks>
        /// <b>PIN sıfırlandıktan sonra kullanıcı oturum açma ekranına yönlendirilmelidir. Bu yöntem, PIN doğrulama işlemlerini atladığı için güvenlik açısından dikkatli kullanılmalıdır.</b>
        /// </remarks>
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

        /// <summary>
        /// Kullanıcının PIN'ini doğrular. Eğer PIN doğruysa, başarısız deneme sayısını sıfırlar; yanlışsa, başarısız deneme sayısını artırır.
        /// </summary>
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
