using Volo.Abp.Modularity;
using Volo.Abp.Application;
using Microsoft.Extensions.DependencyInjection;
using Volo.Abp.Mapperly;

namespace Restaurant.Inventory;

[DependsOn(

    typeof(InventoryApplicationContractsModule),
    typeof(AbpMapperlyModule),
    typeof(AbpDddApplicationModule)
)]
public class InventoryApplicationModule : AbpModule
{
    public override void ConfigureServices(ServiceConfigurationContext context)
    {
        context.Services.AddMapperlyObjectMapper<InventoryApplicationModule>();
    }
}
