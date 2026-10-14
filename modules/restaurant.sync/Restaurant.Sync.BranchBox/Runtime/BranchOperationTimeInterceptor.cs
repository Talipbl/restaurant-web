using System;
using System.Reflection;
using System.Threading.Tasks;
using Restaurant.Shared.Sync;
using Restaurant.Sync.Outbox;
using Volo.Abp.DependencyInjection;
using Volo.Abp.DynamicProxy;
using Volo.Abp.Timing;

namespace Restaurant.Sync.Runtime;

/// <summary>
/// Şube işleminin iş zamanını kutunun bulutla hizalı saatinden kurar. Kutu saati ABP saatinden
/// ayrılabilir; işlem zamanı ABP saatinden alınırsa iş günü tarihi ve buluta giden zamanlar kayar.
/// </summary>
public class BranchOperationTimeInterceptor : AbpInterceptor, ITransientDependency
{
    private readonly IBranchBoxClock _clock;
    private readonly IClock _abpClock;

    public BranchOperationTimeInterceptor(IBranchBoxClock clock, IClock abpClock)
    {
        _clock = clock;
        _abpClock = abpClock;
    }

    public override async Task InterceptAsync(IAbpMethodInvocation invocation)
    {
        if (invocation.Method.GetCustomAttribute<BranchOperationAttribute>(inherit: true) == null)
        {
            await invocation.ProceedAsync();
            return;
        }

        using (OperationTime.Capture(ToOperationTime(_clock.Now)))
        {
            await invocation.ProceedAsync();
        }
    }

    /// <summary>
    /// Kutu saati (monoton, bulutla hizalı) UTC üretir; domain ise ABP <see cref="IClock"/> türünde
    /// (yapılandırmada yerel) çalışır. Yakalanan zaman <c>OpenedAt</c>, <c>OccurredAt</c> ve oluşturma
    /// zamanı olarak yazıldığı için IClock türüne çevrilmezse kutu satırları saat dilimi kadar geride
    /// kalır ve iş günü tarihi kayar.
    /// </summary>
    private DateTime ToOperationTime(DateTime boxNow)
        => _abpClock.Kind == DateTimeKind.Utc ? boxNow.ToUniversalTime() : boxNow.ToLocalTime();
}
