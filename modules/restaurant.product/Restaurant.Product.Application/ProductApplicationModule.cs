using Restaurant.Inventory;
using Volo.Abp.Modularity;
using Volo.Abp.Application;
using Microsoft.Extensions.DependencyInjection;
using Volo.Abp.Mapperly;

namespace Restaurant.Product;

[DependsOn(

    typeof(InventoryDomainModule),
    typeof(ProductApplicationContractsModule),
    typeof(AbpMapperlyModule),
    typeof(AbpDddApplicationModule)
)]
public class ProductApplicationModule : AbpModule
{
    public override void ConfigureServices(ServiceConfigurationContext context)
    {
        context.Services.AddMapperlyObjectMapper<ProductApplicationModule>();
    }
}
