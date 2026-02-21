using Microsoft.Extensions.DependencyInjection;
using Restaurant.Inventory;
using Restaurant.Product;
using Volo.Abp.Application;
using Volo.Abp.AutoMapper;
using Volo.Abp.Modularity;

namespace Restaurant.Recipe;

[DependsOn(
    typeof(ProductDomainModule),
    typeof(RecipeDomainModule),
    typeof(RecipeApplicationContractsModule),
    typeof(AbpAutoMapperModule),
    typeof(AbpDddApplicationModule)
)]
public class RecipeApplicationModule : AbpModule
{
    public override void ConfigureServices(ServiceConfigurationContext context)
    {
        context.Services.AddAutoMapperObjectMapper<RecipeApplicationModule>();

        Configure<AbpAutoMapperOptions>(options =>
        {
            options.AddMaps<RecipeApplicationModule>(validate: true);
        });
    }
}
