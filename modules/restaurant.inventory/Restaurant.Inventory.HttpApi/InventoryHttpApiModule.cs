using Microsoft.Extensions.DependencyInjection;
using Volo.Abp.AspNetCore.Mvc;
using Volo.Abp.Modularity;

namespace Restaurant.Inventory;

[DependsOn(
    typeof(AbpAspNetCoreMvcModule)
)]
public class InventoryHttpApiModule : AbpModule
{
    public override void PreConfigureServices(ServiceConfigurationContext context)
    {
        PreConfigure<IMvcBuilder>(options =>
        {
            options.AddApplicationPartIfNotExists(typeof(InventoryHttpApiModule).Assembly);
        });
    }
}