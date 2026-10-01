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
/// bkz. REST-296 - şube kutusu ile bulut arasındaki senkronizasyon modülü.
///
/// Neden ayrı bir modül: senkron, tek bir iş alanının değil, satış için gereken TÜM katalog
/// verisinin (ürün, menü, kampanya, masa) kutuya taşınmasıdır ve doğası gereği modüller
/// üstüdür. <c>restaurant.shared</c>'a koymak onu tekrar çöplüğe çevirirdi (bkz. ADR.md),
/// <c>restaurant.device</c> ise donanım alanıdır - katalog oraya ait değil. REST-277 (kutu→bulut)
/// da buraya gelecek.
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
