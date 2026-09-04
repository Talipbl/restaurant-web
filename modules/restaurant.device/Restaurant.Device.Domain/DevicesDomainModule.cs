using Restaurant.Shared;
using Volo.Abp.Domain;
using Volo.Abp.Modularity;

namespace Restaurant.Devices;

[DependsOn(
    typeof(DevicesDomainSharedModule),
    typeof(AbpDddDomainModule),
    typeof(SharedDomainModule)
)]
public class DevicesDomainModule : AbpModule
{
}
