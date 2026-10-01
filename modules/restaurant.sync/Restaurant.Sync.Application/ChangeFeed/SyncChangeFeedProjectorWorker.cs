using System;
using System.Threading.Tasks;
using Microsoft.Extensions.DependencyInjection;
using Volo.Abp.BackgroundWorkers;
using Volo.Abp.DependencyInjection;
using Volo.Abp.Threading;

namespace Restaurant.Sync.Application.ChangeFeed;

public class SyncChangeFeedProjectorWorker : AsyncPeriodicBackgroundWorkerBase, ITransientDependency
{
    public SyncChangeFeedProjectorWorker(AbpAsyncTimer timer, IServiceScopeFactory serviceScopeFactory)
        : base(timer, serviceScopeFactory)
    {
        Timer.Period = (int)TimeSpan.FromSeconds(5).TotalMilliseconds;
    }

    protected override async Task DoWorkAsync(PeriodicBackgroundWorkerContext workerContext)
    {
        await workerContext.ServiceProvider.GetRequiredService<SyncChangeFeedProjector>()
            .ProcessBatchAsync(cancellationToken: workerContext.CancellationToken);
    }
}
