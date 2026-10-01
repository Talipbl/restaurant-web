using Restaurant.Shared;
using Volo.Abp.Domain;
using Volo.Abp.Modularity;

namespace Restaurant.Inventory;

[DependsOn(
    typeof(InventoryDomainSharedModule),
    typeof(AbpDddDomainModule),
    typeof(SharedDomainModule)
)]
public class InventoryDomainModule : AbpModule
{

}
