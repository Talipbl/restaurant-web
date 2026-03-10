using Volo.Abp.Domain;
using Volo.Abp.Modularity;

namespace Restaurant.Shared;

[DependsOn(
    typeof(SharedDomainSharedModule),
    typeof(AbpDddDomainModule)
)]
public class SharedDomainModule : AbpModule
{
    public override void ConfigureServices(ServiceConfigurationContext context)
    {

    }
}
