using Restaurant.Shared;
using Volo.Abp.Domain;
using Volo.Abp.Modularity;

namespace Restaurant.Sync;

[DependsOn(
    typeof(SyncDomainSharedModule),
    typeof(AbpDddDomainModule),
    typeof(SharedDomainModule)
)]
public class SyncDomainModule : AbpModule
{
}
