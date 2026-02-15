using Restaurant.Product;
using Restaurant.Inventory;
using Volo.Abp.Modularity;
using Volo.Abp.Application;
using Microsoft.Extensions.DependencyInjection;
using Volo.Abp.Mapperly;

namespace Restaurant.Recipe;

[DependsOn(

    typeof(ProductDomainModule),
    typeof(InventoryDomainModule),
    typeof(RecipeApplicationContractsModule),
    typeof(AbpMapperlyModule),
    typeof(AbpDddApplicationModule)
)]
public class RecipeApplicationModule : AbpModule
{
    public override void ConfigureServices(ServiceConfigurationContext context)
    {
        context.Services.AddMapperlyObjectMapper<RecipeApplicationModule>();
    }
}
