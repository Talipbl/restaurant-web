using System.Threading.Tasks;
using Volo.Abp;
using Volo.Abp.Features;

namespace Restaurant.Shared.Features
{
    /// <summary>
    /// QuotaGuard sınıfı, belirli bir özelliğin (feature) kotasını kontrol etmek ve aşılması durumunda uygun bir hata fırlatmak için kullanılan statik bir yardımcı sınıftır. Bu sınıf, uygulama içinde belirli bir özelliğin kullanım sınırlarını yönetmek için kullanılabilir.
    /// </summary>
    public static class QuotaGuard
    {
        /// <summary>
        /// Belirli bir özelliğin kotasının aşılmadığını doğrular. Eğer mevcut kullanım sayısı, belirlenen kotayı aşarsa, bir BusinessException fırlatılır.
        /// </summary>
        public static async Task EnsureNotExceededAsync(
            IFeatureChecker featureChecker,
            string quotaFeatureName,
            int currentCount,
            string quotaDisplayName)
        {
            var limit = await featureChecker.GetAsync(quotaFeatureName, QuotaFeatures.Unlimited);
            if (limit == QuotaFeatures.Unlimited)
            {
                return;
            }

            if (currentCount >= limit)
            {
                throw new BusinessException(SharedErrorCodes.QuotaExceeded)
                    .WithData("QuotaName", quotaDisplayName)
                    .WithData("CurrentCount", currentCount)
                    .WithData("Limit", limit);
            }
        }
    }
}
