using Localization.Resources.AbpUi;
using Microsoft.Extensions.DependencyInjection;
using Restaurant.Order.Localization;
using Volo.Abp.AspNetCore.Mvc;
using Volo.Abp.Localization;
using Volo.Abp.Modularity;

namespace Restaurant.Order;

[DependsOn(
    typeof(OrderApplicationContractsModule),
    typeof(AbpAspNetCoreMvcModule)
)]
public class OrderHttpApiModule : AbpModule
{
    public override void PreConfigureServices(ServiceConfigurationContext context)
    {
        PreConfigure<IMvcBuilder>(options =>
        {
            options.AddApplicationPartIfNotExists(typeof(OrderHttpApiModule).Assembly);
        });
    }

    public override void ConfigureServices(ServiceConfigurationContext context)
    {
        Configure<AbpLocalizationOptions>(options =>
        {
            options.Resources
                .Get<OrderResource>()
                .AddBaseTypes(typeof(AbpUiResource));
        });
    }
}
