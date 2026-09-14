using System;
using System.Threading.Tasks;
using Microsoft.Extensions.DependencyInjection;
using Volo.Abp.BackgroundWorkers;
using Volo.Abp.DependencyInjection;
using Volo.Abp.Threading;

namespace Restaurant.Sync.Application.ChangeFeed;

public class SyncChangeFeedRetentionWorker : AsyncPeriodicBackgroundWorkerBase, ITransientDependency
{
    public SyncChangeFeedRetentionWorker(AbpAsyncTimer timer, IServiceScopeFactory serviceScopeFactory)
        : base(timer, serviceScopeFactory)
    {
        Timer.Period = (int)TimeSpan.FromHours(1).TotalMilliseconds;
    }

    protected override Task DoWorkAsync(PeriodicBackgroundWorkerContext workerContext)
        => workerContext.ServiceProvider.GetRequiredService<SyncChangeFeedRetentionService>()
            .RunAsync(workerContext.CancellationToken);
}
