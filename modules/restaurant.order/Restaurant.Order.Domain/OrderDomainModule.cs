using Volo.Abp.Domain;
using Volo.Abp.Modularity;

namespace Restaurant.Order.Domain
{
    [DependsOn(
    typeof(OrderDomainSharedModule),
    typeof(AbpDddDomainModule)
)]
    public class OrderDomainModule : AbpModule
    {

    }
}
