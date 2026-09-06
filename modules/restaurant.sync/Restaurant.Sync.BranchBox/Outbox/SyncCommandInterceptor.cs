using System.Reflection;
using System.Threading.Tasks;
using Restaurant.Shared.Sync;
using Volo.Abp.DependencyInjection;
using Volo.Abp.DynamicProxy;

namespace Restaurant.Sync.Outbox;

public class SyncCommandInterceptor : AbpInterceptor, ITransientDependency
{
    private readonly ISyncCommandRecorder _recorder;

    public SyncCommandInterceptor(ISyncCommandRecorder recorder)
    {
        _recorder = recorder;
    }

    public override async Task InterceptAsync(IAbpMethodInvocation invocation)
    {
        var attribute = invocation.Method.GetCustomAttribute<SyncCommandAttribute>(inherit: true);
        if (attribute == null)
        {
            await invocation.ProceedAsync();
            return;
        }

        await invocation.ProceedAsync();
        await _recorder.RecordAsync(invocation, attribute);
    }
}
