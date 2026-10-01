using Localization.Resources.AbpUi;
using Microsoft.Extensions.DependencyInjection;
using System.Net;
using Restaurant.Shared.Localization;
using Volo.Abp.AspNetCore.ExceptionHandling;
using Volo.Abp.AspNetCore.Mvc;
using Volo.Abp.Localization;
using Volo.Abp.Modularity;

namespace Restaurant.Shared;

/// <summary>
/// Shared modülünün şube kutusunda sunulabilen HTTP yüzeyi: vardiya, kasa, şube operasyon
/// durumu, şube bağlamı ve oturum güvenliği (PIN, kilit).
///
/// Neden ayrı bir proje: bir modülü referanslamak o modülün TÜM controller'larını map'ler.
/// Kutu, kiracı ve host yönetimi uç noktalarını (TenantDomain, TenantProfileAdmin, Onboarding,
/// OrganizationUnit, UserPassword, raporlar) sunmamalıdır — şube ağı güvenilir bir ağ değildir.
/// Önceden bu, çalışma zamanında <c>ApiAllowListMiddleware</c> ile perdeleniyordu; artık o
/// controller'lar kutunun sürecine hiç girmiyor. Beyaz liste ikinci savunma hattı olarak duruyor.
///
/// Bu projeye controller eklemek, o uç noktayı ŞUBE LAN'INA AÇMAK demektir. Yönetim uç noktaları
/// <c>Restaurant.Shared.HttpApi</c>'de kalır.
/// </summary>
[DependsOn(
    typeof(SharedApplicationContractsModule),
    typeof(AbpAspNetCoreMvcModule)
)]
public class SharedBranchBoxHttpApiModule : AbpModule
{
    public override void PreConfigureServices(ServiceConfigurationContext context)
    {
        PreConfigure<IMvcBuilder>(options =>
        {
            options.AddApplicationPartIfNotExists(typeof(SharedBranchBoxHttpApiModule).Assembly);
        });
    }

    public override void ConfigureServices(ServiceConfigurationContext context)
    {
        Configure<AbpLocalizationOptions>(options =>
        {
            options.Resources
                .Get<SharedResource>()
                .AddBaseTypes(typeof(AbpUiResource));
        });

        // bkz. REST-295 - tek-yazar ihlali bir yetki sorunu değil, bir ÇAKIŞMADIR: kayıt vardır,
        // çağıran da yetkilidir, ama şu anda başka bir otorite ona yazmaktadır. İstemci bunu
        // gördüğünde yeniden denemez, sahibi olan tarafa yönlendirir.
        Configure<AbpExceptionHttpStatusCodeOptions>(options =>
        {
            options.Map(SharedErrorCodes.WriteAuthorityMismatch, HttpStatusCode.Conflict);
            options.Map(SharedErrorCodes.OwnershipVersionMismatch, HttpStatusCode.Conflict);
            options.Map(SharedErrorCodes.OwnershipTransferNotAllowed, HttpStatusCode.Conflict);
            options.Map(SharedErrorCodes.OwnershipReleaseRequiresClosedAggregate, HttpStatusCode.Conflict);
        });
    }
}
