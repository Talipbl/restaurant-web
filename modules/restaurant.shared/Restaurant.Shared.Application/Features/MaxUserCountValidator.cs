using System.Threading.Tasks;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Localization;
using Restaurant.Shared.Localization;
using Volo.Abp.DependencyInjection;
using Volo.Abp.Features;
using Volo.Abp.Identity;

namespace Restaurant.Shared.Features
{
    /// <summary>
    /// Kullanıcı sayısı kotasını doğrulayan bir kullanıcı doğrulayıcıdır. Bu sınıf, yeni bir kullanıcı oluşturulurken mevcut kullanıcı sayısının belirlenen kotayı aşmadığını kontrol eder. Eğer kota aşılırsa, uygun bir hata mesajı ile başarısız bir sonuç döndürür. Mevcut kullanıcı güncelleniyorsa, kota doğrulaması yapılmaz çünkü bu işlem kullanıcı sayısını değiştirmez.
    /// </summary>
    public class MaxUserCountValidator : IUserValidator<IdentityUser>, ITransientDependency
    {
        private readonly IFeatureChecker _featureChecker;
        private readonly IIdentityUserRepository _userRepository;
        private readonly IStringLocalizer<SharedResource> _localizer;

        public MaxUserCountValidator(
            IFeatureChecker featureChecker,
            IIdentityUserRepository userRepository,
            IStringLocalizer<SharedResource> localizer)
        {
            _featureChecker = featureChecker;
            _userRepository = userRepository;
            _localizer = localizer;
        }

        public async Task<IdentityResult> ValidateAsync(UserManager<IdentityUser> manager, IdentityUser user)
        {
            var existing = await _userRepository.FindAsync(user.Id);
            if (existing != null)
            {
                return IdentityResult.Success;
            }

            var limit = await _featureChecker.GetAsync(QuotaFeatures.MaxUsers, QuotaFeatures.Unlimited);
            if (limit == QuotaFeatures.Unlimited)
            {
                return IdentityResult.Success;
            }

            var currentCount = await _userRepository.GetCountAsync();
            if (currentCount < limit)
            {
                return IdentityResult.Success;
            }

            var quotaName = _localizer["Feature:Quotas.MaxUsers"].Value;
            var message = _localizer["Shared:Quota:Exceeded"].Value
                .Replace("{QuotaName}", quotaName)
                .Replace("{CurrentCount}", currentCount.ToString())
                .Replace("{Limit}", limit.ToString());

            return IdentityResult.Failed(new IdentityError
            {
                Code = SharedErrorCodes.QuotaExceeded,
                Description = message
            });
        }
    }
}
