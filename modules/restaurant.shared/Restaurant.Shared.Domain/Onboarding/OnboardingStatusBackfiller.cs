using System;
using System.Threading.Tasks;
using Restaurant.Shared.Enums;
using Restaurant.Shared.Settings;
using Volo.Abp.Domain.Services;
using Volo.Abp.SettingManagement;

namespace Restaurant.Shared.Onboarding;

/// <summary>
/// Onboarding durumunu geri doldurmak için bir hizmettir. Bu, özellikle eski kiracılar için onboarding durumunu varsayılan bir değere ayarlamak için kullanılır.
/// </summary>
public class OnboardingStatusBackfiller : DomainService
{
    private readonly ISettingManager _settingManager;

    public OnboardingStatusBackfiller(ISettingManager settingManager)
    {
        _settingManager = settingManager;
    }

    /// <summary>
    /// Kiracıyı, ancak onboarding durumu HİÇ yazılmamışsa muaf tutar.
    /// </summary>
    /// <returns>Muafiyet yazıldıysa true; kiracıya dokunulmadıysa false.</returns>
    public virtual async Task<bool> BackfillAsync(Guid tenantId)
    {
        var status = await _settingManager.GetOrNullForTenantAsync(
            OnboardingSettings.Status, tenantId, fallback: false);

        // Idempotenlik ve güvenlik aynı kontrolden geliyor: ikinci çalıştırmada da, devam eden
        // bir onboarding'de de değer YAZILMIŞ olduğu için buradan geri dönülür.
        if (status != null)
        {
            return false;
        }

        await _settingManager.SetForTenantAsync(
            tenantId, OnboardingSettings.Status, nameof(OnboardingStatus.Completed));

        return true;
    }
}
