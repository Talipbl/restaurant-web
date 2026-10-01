using Restaurant.Inventory;
using Restaurant.Shared;
using Volo.Abp.Domain;
using Volo.Abp.Modularity;

namespace Restaurant.Products;

[DependsOn(
    typeof(InventoryDomainModule),
    typeof(ProductDomainSharedModule),
    typeof(AbpDddDomainModule),
    typeof(SharedDomainModule)
)]
public class ProductDomainModule : AbpModule
{

}
