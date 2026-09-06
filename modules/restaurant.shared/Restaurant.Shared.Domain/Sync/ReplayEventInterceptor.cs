using System.Reflection;
using System.Threading.Tasks;
using Volo.Abp.DependencyInjection;
using Volo.Abp.DynamicProxy;

namespace Restaurant.Shared.Sync;

public class ReplayEventInterceptor : AbpInterceptor, ITransientDependency
{
    public override Task InterceptAsync(IAbpMethodInvocation invocation)
    {
        var implementationType = invocation.TargetObject.GetType();
        if (implementationType.Namespace == "Castle.Proxies" && implementationType.BaseType != null)
            implementationType = implementationType.BaseType;
        var behavior = implementationType.GetCustomAttribute<ReplayBehaviorAttribute>();
        return ReplayContext.Operation != null && invocation.Method.Name == "HandleEventAsync"
            && behavior?.Behavior == ReplayBehavior.SuppressExternalEffect
            ? Task.CompletedTask : invocation.ProceedAsync();
    }
}
