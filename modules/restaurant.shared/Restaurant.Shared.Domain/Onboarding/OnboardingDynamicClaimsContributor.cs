using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Principal;
using System.Threading.Tasks;
using Restaurant.Shared.Enums;
using Restaurant.Shared.Security;
using Restaurant.Shared.Settings;
using Volo.Abp.Identity;
using Volo.Abp.MultiTenancy;
using Volo.Abp.Security.Claims;
using Volo.Abp.Settings;

namespace Restaurant.Shared.Onboarding;

/// <summary>
/// bkz. REST-269 - "bu kiracının ilk kurulumu tamamlandı mı" sorusunu HER istekte çalıştırır ve
/// sonucu <see cref="OnboardingClaimTypes.OnboardingPending"/> claim'i olarak principal'a
/// ekler/kaldırır.
///
/// SessionLockDynamicClaimsContributor İLE AYNI gerekçeyle Dynamic Claims kullanılıyor: proje
/// Bearer token'lı API çağrılarını da destekliyor ve statik bir cookie claim'i onları korumazdı.
/// Ayrıca wizard tamamlandığı anda claim kendiliğinden düşer - kullanıcının yeniden giriş
/// yapması ya da token'ının yenilenmesi gerekmez.
///
/// Durum ayarı distributed cache'li olduğu için bu kontrol her istekte DB'ye gitmez.
///
/// WebModule.cs'te AbpClaimsPrincipalFactoryOptions.DynamicContributors'a EKLENMEDEN devreye
/// girmez.
/// </summary>
public class OnboardingDynamicClaimsContributor : AbpDynamicClaimsPrincipalContributorBase
{
    public override async Task ContributeAsync(AbpClaimsPrincipalContributorContext context)
    {
        var identity = context.ClaimsPrincipal.Identities.FirstOrDefault();
        var userId = identity?.FindUserId();
        if (userId == null)
        {
            return;
        }

        // Host kullanıcısının onboarding'i yoktur; kiracıya ait olmayan bir oturuma bu claim
        // eklenirse host admin kendi panelinden kilitlenirdi.
        var currentTenant = context.GetRequiredService<ICurrentTenant>();
        if (currentTenant.Id == null)
        {
            return;
        }

        // Kurulumu YALNIZCA işletme sahibi (davetle giriş yapan seed admin kullanıcısı)
        // yapabilir/yapmak ZORUNDADIR. Bu claim olmadan personel hesapları wizard'a hiç
        // yönlendirilmez - onboarding_pending, sahibin dışındaki kullanıcılar için asla
        // eklenmez. bkz. OnboardingAppService'teki aynı kontrol (AppService, arayüzü atlayıp
        // API'ye doğrudan istek atan bir personel hesabına karşı ikinci savunma hattıdır).
        var userNameClaim = identity!.FindFirst(AbpClaimTypes.UserName)?.Value;
        if (!string.Equals(userNameClaim, IdentityDataSeedContributor.AdminUserNameDefaultValue, StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        var settingProvider = context.GetRequiredService<ISettingProvider>();
        var status = await settingProvider.GetOrNullAsync(OnboardingSettings.Status);

        var isPending = status != nameof(OnboardingStatus.Completed);

        await AddDynamicClaimsAsync(context, identity!, new List<AbpDynamicClaim>
        {
            new(OnboardingClaimTypes.OnboardingPending, isPending ? OnboardingClaimTypes.TrueValue : null)
        });
    }
}
