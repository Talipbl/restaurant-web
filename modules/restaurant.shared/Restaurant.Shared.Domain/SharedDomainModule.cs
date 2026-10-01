using Microsoft.Extensions.DependencyInjection;
using Restaurant.Shared.Organizations;
using Volo.Abp.Domain;
using Volo.Abp.Modularity;

namespace Restaurant.Shared;

[DependsOn(
    typeof(SharedDomainSharedModule),
    typeof(AbpDddDomainModule)
)]
public class SharedDomainModule : AbpModule
{
    public override void PreConfigureServices(ServiceConfigurationContext context)
    {
        context.Services.OnRegistered(registration =>
        {
            var type = registration.ImplementationType;
            if (type.Namespace?.StartsWith("Restaurant.", System.StringComparison.Ordinal) != true) return;
            if (!System.Linq.Enumerable.Any(type.GetInterfaces(), i => i.IsGenericType &&
                i.GetGenericTypeDefinition() == typeof(Volo.Abp.EventBus.ILocalEventHandler<>))) return;
            if (!System.Attribute.IsDefined(type, typeof(Sync.ReplayBehaviorAttribute)))
                throw new System.InvalidOperationException($"Replay davranışı sınıflandırılmamış: {type.FullName}");
            registration.Interceptors.TryAdd<Sync.ReplayEventInterceptor>();
        });
    }

    public override void ConfigureServices(ServiceConfigurationContext context)
    {
        context.Services.AddTransient<IBranchOperationGuard, BranchOperationStateManager>();
        context.Services.AddTransient<IBusinessDayGuard, BusinessDayManager>();
        context.Services.AddTransient<IBusinessDayOpeningPolicy, AllowBusinessDayOpeningPolicy>();
        context.Services.AddTransient<ICashSessionGuard, CashSessionManager>();
        context.Services.AddTransient<IOpenOrderCountProvider, DefaultOpenOrderCountProvider>();
    }
}
