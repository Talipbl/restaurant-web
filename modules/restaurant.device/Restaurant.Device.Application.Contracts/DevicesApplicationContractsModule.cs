using Volo.Abp.Application;
using Volo.Abp.Authorization;
using Volo.Abp.Modularity;

namespace Restaurant.Devices;

[DependsOn(
    typeof(DevicesDomainSharedModule),
    typeof(AbpAuthorizationModule),
    typeof(AbpDddApplicationContractsModule)
)]
public class DevicesApplicationContractsModule : AbpModule
{
}
