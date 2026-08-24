using System.Collections.Generic;
using System.Linq;
using System.Security.Principal;
using System.Threading.Tasks;
using Volo.Abp.Security.Claims;

namespace Restaurant.Shared.Security
{
    /// <summary>
    /// bkz. REST-231 - ABP Dynamic Claims altyapısı üzerinden HER istekte (hem çerez hem Bearer
    /// token ile gelenlerde) "bu kullanıcı şu an kilitli mi" sorgusunu çalıştırır ve sonucu
    /// <see cref="SessionLockClaimTypes.SessionLocked"/> claim'i olarak principal'a ekler/kaldırır.
    ///
    /// Bilinçli olarak Jira'daki "cookie'ye SignInAsync ile yaz" mekanizması yerine bu kullanıldı:
    /// bu proje zaten ForwardIdentityAuthenticationForBearer kullanıyor (WebModule) - React SPA'nın
    /// Bearer token'lı API çağrıları çerezi hiç görmez. Statik bir cookie claim'i bu çağrıları
    /// KORUMAZDI. Dynamic Claims her istekte sunucu tarafında yeniden hesaplandığı için hem çerez
    /// hem Bearer token'lı isteklerde aynı şekilde çalışır - token ne zaman verilmiş olursa olsun.
    ///
    /// WebModule.cs'te AbpClaimsPrincipalFactoryOptions.DynamicContributors'a EKLENMEDEN devreye
    /// girmez (AbpClaimsPrincipalFactory.InternalCreateAsync yalnızca oradaki tipleri DI'dan çözer).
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
