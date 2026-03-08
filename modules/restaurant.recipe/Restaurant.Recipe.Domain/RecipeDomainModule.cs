using Volo.Abp.Domain;
using Volo.Abp.Modularity;

namespace Restaurant.Recipes;

[DependsOn(
    typeof(RecipeDomainSharedModule),
    typeof(AbpDddDomainModule)
)]
public class RecipeDomainModule : AbpModule
{

}
