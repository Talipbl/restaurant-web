using Microsoft.Extensions.DependencyInjection;
using Restaurant.Shared;
using Volo.Abp.Application;
using Volo.Abp.AutoMapper;
using Volo.Abp.Modularity;

namespace Restaurant.Products;

[DependsOn(
    typeof(ProductDomainModule),
    typeof(ProductApplicationContractsModule),
    typeof(AbpAutoMapperModule),
    typeof(AbpDddApplicationModule)
)]  
public class ProductApplicationModule : AbpModule
{
    public override void ConfigureServices(ServiceConfigurationContext context)
    {
        context.Services.AddAutoMapperObjectMapper<ProductApplicationModule>();

        Configure<AbpAutoMapperOptions>(options =>
        {
            options.AddMaps<ProductApplicationModule>(validate: true);
        });
    }
}
