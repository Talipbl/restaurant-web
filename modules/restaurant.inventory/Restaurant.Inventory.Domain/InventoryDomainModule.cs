using Volo.Abp.Domain;
using Volo.Abp.Modularity;

namespace Restaurant.Inventory;

[DependsOn(
    typeof(InventoryDomainSharedModule),
    typeof(AbpDddDomainModule)
)]
public class InventoryDomainModule : AbpModule
{

}
