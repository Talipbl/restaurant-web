using Microsoft.Extensions.DependencyInjection;
using Restaurant.Shared;
using Restaurant.Sync.Events;
using Volo.Abp;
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
    public override void ConfigureServices(ServiceConfigurationContext context)
    {
        Configure<SyncEventOptions>(options =>
        {
            foreach (var (eventType, aggregate) in SyncEventTypes.Aggregates)
            {
                options.AddEventType(eventType, aggregate);
            }
        });
    }

    public override void OnApplicationInitialization(ApplicationInitializationContext context)
    {
        // Zincir oluşurken eksik halkaları log'a yazar; açılış eksik halkayla durmaz.
        context.ServiceProvider.GetRequiredService<SyncEventUpcasterChain>();
    }
}
