using Restaurant.Shared;
using Volo.Abp.Domain;
using Volo.Abp.Modularity;

namespace Restaurant.Order
{
    [DependsOn(
    typeof(OrderDomainSharedModule),
    typeof(AbpDddDomainModule),
    typeof(SharedDomainModule)
)]
    public class OrderDomainModule : AbpModule
    {

    }
}
