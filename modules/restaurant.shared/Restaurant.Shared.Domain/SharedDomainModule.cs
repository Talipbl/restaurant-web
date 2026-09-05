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
    public override void ConfigureServices(ServiceConfigurationContext context)
    {
        context.Services.AddTransient<IBranchOperationGuard, BranchOperationStateManager>();
        context.Services.AddTransient<IBusinessDayGuard, BusinessDayManager>();
        context.Services.AddTransient<IBusinessDayOpeningPolicy, AllowBusinessDayOpeningPolicy>();
        context.Services.AddTransient<ICashSessionGuard, CashSessionManager>();
        context.Services.AddTransient<IOpenOrderCountProvider, DefaultOpenOrderCountProvider>();
    }
}
