using Restaurant.Sync.Localization;
using Volo.Abp.Domain;
using Volo.Abp.Localization;
using Volo.Abp.Localization.ExceptionHandling;
using Volo.Abp.Modularity;
using Volo.Abp.Validation;
using Volo.Abp.Validation.Localization;
using Volo.Abp.VirtualFileSystem;

namespace Restaurant.Sync;

/// <summary>
/// Şube kutusu ile bulut arasındaki senkronizasyon modülü (iki yönde).
///
/// Neden ayrı bir modül: senkron tek bir iş alanının değil, satış için gereken TÜM verinin
/// (ürün, menü, kampanya, masa) taşınmasıdır ve modüller üstüdür. <c>restaurant.shared</c>'a
/// koymak onu tekrar çöplüğe çevirirdi (bkz. ADR.md); <c>restaurant.device</c> ise donanım alanıdır.
/// </summary>
[DependsOn(
    typeof(AbpValidationModule),
    typeof(AbpDddDomainSharedModule)
)]
public class SyncDomainSharedModule : AbpModule
{
    public override void ConfigureServices(ServiceConfigurationContext context)
    {
        Configure<AbpVirtualFileSystemOptions>(options =>
        {
            options.FileSets.AddEmbedded<SyncDomainSharedModule>();
        });

        Configure<AbpLocalizationOptions>(options =>
        {
            options.Resources
                .Add<SyncResource>("en")
                .AddBaseTypes(typeof(AbpValidationResource))
                .AddVirtualJson("/Localization/Sync");
        });

        Configure<AbpExceptionLocalizationOptions>(options =>
        {
            options.MapCodeNamespace("Sync", typeof(SyncResource));
        });
    }
}
