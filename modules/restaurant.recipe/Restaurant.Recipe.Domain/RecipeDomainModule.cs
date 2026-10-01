using Restaurant.Shared;
using Volo.Abp.Domain;
using Volo.Abp.Modularity;

namespace Restaurant.Recipes;

[DependsOn(
    typeof(RecipeDomainSharedModule),
    typeof(AbpDddDomainModule),
    typeof(SharedDomainModule)
)]
public class RecipeDomainModule : AbpModule
{

}
