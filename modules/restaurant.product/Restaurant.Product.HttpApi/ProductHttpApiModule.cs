using Restaurant.Inventory;
using Localization.Resources.AbpUi;
using Microsoft.Extensions.DependencyInjection;
using Restaurant.Products.Localization;
using Volo.Abp.AspNetCore.Mvc;
using Volo.Abp.Localization;
using Volo.Abp.Modularity;

namespace Restaurant.Products;

[DependsOn(
    typeof(InventoryHttpApiModule),
    typeof(ProductApplicationContractsModule),
    typeof(ProductBranchBoxHttpApiModule),
    typeof(AbpAspNetCoreMvcModule)
)]
public class ProductHttpApiModule : AbpModule
{
    public override void PreConfigureServices(ServiceConfigurationContext context)
    {
        PreConfigure<IMvcBuilder>(options =>
        {
            options.AddApplicationPartIfNotExists(typeof(ProductHttpApiModule).Assembly);
        });
    }
    public override void ConfigureServices(ServiceConfigurationContext context)
    {
        Configure<AbpLocalizationOptions>(options =>
        {
            options.Resources
                .Get<ProductResource>()
                .AddBaseTypes(typeof(AbpUiResource));
        });
    }
}