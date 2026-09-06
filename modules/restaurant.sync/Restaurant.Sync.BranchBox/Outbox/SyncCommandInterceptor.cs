using System.Reflection;
using System.Threading.Tasks;
using Restaurant.Shared.Sync;
using Volo.Abp.DependencyInjection;
using Volo.Abp.DynamicProxy;

namespace Restaurant.Sync.Outbox;

public class SyncCommandInterceptor : AbpInterceptor, ITransientDependency
{
    private readonly ISyncCommandRecorder _recorder;
    private readonly Volo.Abp.Timing.IClock _clock;

    public SyncCommandInterceptor(ISyncCommandRecorder recorder, Volo.Abp.Timing.IClock clock)
    {
        _recorder = recorder;
        _clock = clock;
    }

    public override async Task InterceptAsync(IAbpMethodInvocation invocation)
    {
        var attribute = invocation.Method.GetCustomAttribute<SyncCommandAttribute>(inherit: true);
        if (attribute == null || ReplayContext.Operation != null)
        {
            await invocation.ProceedAsync();
            return;
        }

        using var time = ReplayContext.CaptureTime(_clock.Now);
        await invocation.ProceedAsync();
        await _recorder.RecordAsync(invocation, attribute);
    }
}
