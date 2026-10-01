using Localization.Resources.AbpUi;
using Microsoft.Extensions.DependencyInjection;
using Restaurant.Shared.Localization;
using Volo.Abp.AspNetCore.Mvc;
using Volo.Abp.Localization;
using Volo.Abp.Modularity;

namespace Restaurant.Shared;

/// <summary>
/// Shared modülünün BULUT tarafı HTTP yüzeyi: kiracı yönetimi, onboarding, şube ağacı, parola,
/// denetim kayıtları ve raporlar. Şube kutusunda sunulabilen uç noktalar ayrı bir projededir
/// (<see cref="SharedBranchBoxHttpApiModule"/>) ve buradan DependsOn ile gelir — bulut host'u tek
/// referansla ikisini de alır, kutu ise yalnızca kendi dilimini referanslar.
///
/// Buraya eklenen bir controller kutuya SIZMAZ. Kutuda görünmesi gereken bir uç nokta varsa
/// bilinçli olarak diğer projeye eklenir.
/// </summary>
[DependsOn(
    typeof(SharedApplicationContractsModule),
    typeof(SharedBranchBoxHttpApiModule),
    typeof(AbpAspNetCoreMvcModule)
)]
public class SharedHttpApiModule : AbpModule
{
    public override void PreConfigureServices(ServiceConfigurationContext context)
    {
        PreConfigure<IMvcBuilder>(options =>
        {
            options.AddApplicationPartIfNotExists(typeof(SharedHttpApiModule).Assembly);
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
    }
}