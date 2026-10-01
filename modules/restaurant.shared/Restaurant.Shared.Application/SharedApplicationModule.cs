using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using Restaurant.Order;
using Restaurant.Products;
using Restaurant.Shared.Core;
using Restaurant.Shared.Features;
using Volo.Abp.Application;
using Volo.Abp.Identity;
using Volo.Abp.Modularity;
using Volo.Abp.SettingManagement;

namespace Restaurant.Shared;

[DependsOn(
    typeof(SharedDomainModule),
    typeof(SharedApplicationContractsModule),
    typeof(SharedCoreModule),
    typeof(AbpDddApplicationModule),
    typeof(AbpSettingManagementApplicationModule),
    typeof(OrderApplicationContractsModule),
    typeof(ProductApplicationContractsModule)
)]
public class SharedApplicationModule: AbpModule
{
    public override void ConfigureServices(ServiceConfigurationContext context)
    {
        context.Services.AddMapsterObjectMapper<SharedApplicationModule>();

        // Add a custom user validator to enforce the maximum user count feature
        context.Services.AddTransient<IUserValidator<IdentityUser>, MaxUserCountValidator>();
    }
}
