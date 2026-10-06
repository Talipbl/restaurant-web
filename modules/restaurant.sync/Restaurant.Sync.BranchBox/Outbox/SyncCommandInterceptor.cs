using System;
using System.Reflection;
using System.Threading.Tasks;
using Restaurant.Shared.Sync;
using Volo.Abp.DependencyInjection;
using Volo.Abp.DynamicProxy;
using Volo.Abp.Timing;

namespace Restaurant.Sync.Outbox;

public class SyncCommandInterceptor : AbpInterceptor, ITransientDependency
{
    private readonly ISyncCommandRecorder _recorder;
    private readonly IBranchBoxClock _clock;
    private readonly IClock _abpClock;

    public SyncCommandInterceptor(ISyncCommandRecorder recorder, IBranchBoxClock clock, IClock abpClock)
    {
        _recorder = recorder;
        _clock = clock;
        _abpClock = abpClock;
    }

    public override async Task InterceptAsync(IAbpMethodInvocation invocation)
    {
        var attribute = invocation.Method.GetCustomAttribute<SyncCommandAttribute>(inherit: true);
        if (attribute == null || ReplayContext.Operation != null)
        {
            await invocation.ProceedAsync();
            return;
        }

        using var time = ReplayContext.CaptureTime(ToOperationTime(_clock.Now));
        using var attachments = ReplayContext.CaptureAttachments();
        await invocation.ProceedAsync();
        await _recorder.RecordAsync(invocation, attribute);
    }

    /// <summary>
    /// Kutu saati (monoton, bulutla hizalı) UTC üretir; domain ve bulut ise ABP <see cref="IClock"/>
    /// türünde (yapılandırmada yerel) çalışır. Yakalanan zaman <c>OpenedAt</c>, <c>OccurredAt</c> ve
    /// oluşturma zamanı olarak yazıldığı için IClock türüne çevrilmezse kutu satırları saat dilimi
    /// kadar geride kalır, iş günü tarihi kayar ve replay sonucu bulutla eşleşmez.
    /// </summary>
    private DateTime ToOperationTime(DateTime boxNow)
        => _abpClock.Kind == DateTimeKind.Utc ? boxNow.ToUniversalTime() : boxNow.ToLocalTime();
}
