using Microsoft.Extensions.DependencyInjection;
using Restaurant.Shared.Core;
using Volo.Abp.Application;
using Volo.Abp.Identity;
using Volo.Abp.Modularity;

namespace Restaurant.Devices;

[DependsOn(
    typeof(DevicesDomainModule),
    typeof(DevicesApplicationContractsModule),
    typeof(SharedCoreModule),
    typeof(AbpDddApplicationModule),
    typeof(AbpIdentityDomainModule)
)]
public class DevicesApplicationModule : AbpModule
{
    public override void ConfigureServices(ServiceConfigurationContext context)
    {
        // Eşlemeler bire bir; Mapster convention'ına güveniliyor, tanım yazılmıyor.
        context.Services.AddMapsterObjectMapper<DevicesApplicationModule>();
    }
}
