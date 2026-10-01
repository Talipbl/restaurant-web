using Volo.Abp.Application;
using Volo.Abp.Modularity;

namespace Restaurant.Sync;

[DependsOn(
    typeof(SyncDomainSharedModule),
    typeof(AbpDddApplicationContractsModule)
)]
public class SyncApplicationContractsModule : AbpModule
{
}
