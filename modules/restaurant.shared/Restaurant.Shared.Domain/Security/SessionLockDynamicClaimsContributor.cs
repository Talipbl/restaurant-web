using System.Collections.Generic;
using System.Linq;
using System.Security.Principal;
using System.Threading.Tasks;
using Volo.Abp.Security.Claims;

namespace Restaurant.Shared.Security
{
    /// <summary>
    /// Kullanıcının oturum kilidini her istekte kontrol eden ve buna göre dinamik bir claim ekleyen bir sınıftır.
    /// </summary>
    public class SessionLockDynamicClaimsContributor : AbpDynamicClaimsPrincipalContributorBase
    {
        public override async Task ContributeAsync(AbpClaimsPrincipalContributorContext context)
        {
            var identity = context.ClaimsPrincipal.Identities.FirstOrDefault();
            var userId = identity?.FindUserId();
            if (userId == null)
            {
                return;
            }

            var sessionLockManager = context.GetRequiredService<UserSessionLockManager>();
            var isLocked = await sessionLockManager.IsLockedAsync(userId.Value);

            await AddDynamicClaimsAsync(context, identity!, new List<AbpDynamicClaim>
            {
                new(SessionLockClaimTypes.SessionLocked, isLocked ? SessionLockClaimTypes.TrueValue : null)
            });
        }
    }
}
