using Restaurant.Inventory;
using Volo.Abp.Domain;
using Volo.Abp.Modularity;

namespace Restaurant.Products;

[DependsOn(
    typeof(InventoryDomainModule),
    typeof(ProductDomainSharedModule),
    typeof(AbpDddDomainModule)
)]
public class ProductDomainModule : AbpModule
{

}
