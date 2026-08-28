using System;
using System.Threading.Tasks;
using Microsoft.Extensions.DependencyInjection;
using Volo.Abp.BackgroundWorkers;
using Volo.Abp.DependencyInjection;
using Volo.Abp.Threading;

namespace Restaurant.Shared.MultiTenancy;

/// <summary>Doğrulanmış özel alan adlarını günde bir yeniden kontrol eder.</summary>
public class TenantDomainRecheckWorker : AsyncPeriodicBackgroundWorkerBase, ITransientDependency
{
    public TenantDomainRecheckWorker(AbpAsyncTimer timer, IServiceScopeFactory serviceScopeFactory)
        : base(timer, serviceScopeFactory)
    {
        Timer.Period = (int)TimeSpan.FromHours(24).TotalMilliseconds;
    }

    protected override async Task DoWorkAsync(PeriodicBackgroundWorkerContext workerContext)
    {
        var manager = workerContext.ServiceProvider.GetRequiredService<TenantDomainManager>();
        await manager.RecheckAllVerifiedAsync();
    }
}
