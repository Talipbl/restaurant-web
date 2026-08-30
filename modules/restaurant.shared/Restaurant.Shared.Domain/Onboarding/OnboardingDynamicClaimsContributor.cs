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
/// Kiracının onboarding durumunu her istekte kontrol eden ve claim olarak ekleyen contributor.
/// bkz. <see cref="OnboardingClaimTypes.OnboardingPending"/>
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

        // Kurulumu yalnıza işletme sahibinin yapabilmesi için onboarding claim'i yalnızca admin kullanıcısına eklenir.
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
