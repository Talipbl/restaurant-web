using Restaurant.Shared.Security;
using Volo.Abp.AspNetCore;
using Volo.Abp.Modularity;
using Volo.Abp.Security.Claims;

namespace Restaurant.Shared;

/// <summary>
/// bkz. REST-297 - her iki host'un da kullandığı istek hattı ara katmanları.
///
/// <para>
/// <b>Neden ayrı bir proje:</b> <see cref="Middlewares.RequirePinSetupMiddleware"/> ve
/// <see cref="Middlewares.SessionLockEnforcementMiddleware"/> hem bulut host'unda hem şube
/// kutusunda çalışmak zorunda, ama ikisi de domain servisine (<c>UserPinManager</c>) ve ASP.NET
/// Core'a birlikte ihtiyaç duyuyor. <c>*.HttpApi</c> projelerine konsalardı HttpApi → Domain
/// kenarı açılırdı (ABP'de HttpApi yalnız Application.Contracts'a bakar); host'ta bırakılsalardı
/// kutuda kopyalanmaları gerekirdi ve iki kopyanın istisna listeleri zamanla ayrışırdı — bu
/// listelerin ayrışması demek, bir host'ta auth bootstrap ucunun zorlamaya takılması ve sonsuz
/// login döngüsü demektir (FED-160'ta canlıda yaşandı).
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
    /// Kayıt önceden yalnızca bulut host'undaydı. Ara katmanı kutuya taşımak tek başına
    /// YETMİYORDU: kutu <c>UseDynamicClaims()</c> çağırıyor ama katkı sağlayıcı kayıtlı
    /// olmadığı için claim hiç oluşmuyor ve <see cref="Middlewares.SessionLockEnforcementMiddleware"/>
    /// sessizce etkisiz kalıyordu — kilitli kullanıcı kutuda her yere erişebiliyordu. Testte
    /// korumalı uç 423 yerine 204 dönünce görüldü. Zorlamayla onu besleyen claim'in aynı yerde
    /// durması, ikisinin bir daha ayrışmamasını sağlıyor.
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
