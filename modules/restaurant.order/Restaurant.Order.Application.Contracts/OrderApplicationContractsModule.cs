using Volo.Abp.Application;
using Volo.Abp.Authorization;
using Volo.Abp.Modularity;

namespace Restaurant.Order
{
    [DependsOn(
    typeof(AbpAuthorizationModule),
    typeof(AbpDddApplicationContractsModule)
)]
    public class OrderApplicationContractsModule : AbpModule
    {

    }
}
