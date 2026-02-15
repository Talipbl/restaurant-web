using Volo.Abp.Domain;
using Volo.Abp.Modularity;

namespace Restaurant.Recipe;

[DependsOn(
    typeof(RecipeDomainSharedModule),
    typeof(AbpDddDomainModule)
)]
public class RecipeDomainModule : AbpModule
{

}
