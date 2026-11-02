using Restaurant.Shared.Security;
using Volo.Abp.AspNetCore;
using Volo.Abp.Modularity;
using Volo.Abp.Security.Claims;

namespace Restaurant.Shared;

/// <summary>
/// Her iki host'un da kullandığı istek hattı ara katmanları.
///
/// <para>
/// <b>Neden ayrı bir proje:</b> <see cref="Middlewares.RequirePinSetupMiddleware"/> ve
/// <see cref="Middlewares.SessionLockEnforcementMiddleware"/> iki host'ta da çalışır ve domain
/// servisine (<c>UserPinManager</c>) ihtiyaç duyar. <c>*.HttpApi</c>'ye konsalardı HttpApi → Domain
/// kenarı açılırdı; host'ta kopyalansalardı istisna listeleri ayrışır, auth bootstrap ucu zorlamaya
/// takılıp sonsuz login döngüsü doğardı.
/// </para>
///
/// <para>
/// Burası yalnızca istek hattı içindir; uç nokta (controller) buraya eklenmez.
/// </para>
/// </summary>
[DependsOn(
    typeof(SharedDomainModule),
    typeof(AbpAspNetCoreModule)
)]
public class SharedAspNetCoreModule : AbpModule
{
    /// <summary>
    /// Oturum kilidi claim'ini üreten katkı sağlayıcı burada kaydedilir.
    ///
    /// <para>
    /// Ara katman tek başına yetmez: katkı sağlayıcı kayıtlı değilse <c>UseDynamicClaims()</c>
    /// çağrılsa da claim oluşmaz ve <see cref="Middlewares.SessionLockEnforcementMiddleware"/>
    /// sessizce etkisiz kalır — kilitli kullanıcı her yere erişir (korumalı uç 423 yerine 204
    /// döner). Zorlama ile onu besleyen claim bu yüzden aynı modülde, iki host için birlikte kaydedilir.
    /// </para>
    /// </summary>
    public override void ConfigureServices(ServiceConfigurationContext context)
    {
        Configure<AbpClaimsPrincipalFactoryOptions>(options =>
        {
            options.IsDynamicClaimsEnabled = true;

            if (!options.DynamicContributors.Contains(typeof(SessionLockDynamicClaimsContributor)))
            {
                options.DynamicContributors.Add(typeof(SessionLockDynamicClaimsContributor));
            }
        });
    }
}
