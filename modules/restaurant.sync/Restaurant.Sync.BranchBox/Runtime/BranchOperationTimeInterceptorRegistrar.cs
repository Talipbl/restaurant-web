using System.Linq;
using System.Reflection;
using Restaurant.Shared.Sync;
using Volo.Abp.DependencyInjection;

namespace Restaurant.Sync.Runtime;

public static class BranchOperationTimeInterceptorRegistrar
{
    public static void RegisterIfNeeded(IOnServiceRegistredContext context)
    {
        if (context.ImplementationType
            .GetMethods(BindingFlags.Instance | BindingFlags.Public)
            .Any(method => method.GetCustomAttribute<BranchOperationAttribute>(inherit: true) != null))
        {
            // UoW registrar'ı ABP'nin PreConfigure aşamasında daha önce eklendiğinden UoW dış,
            // bu interceptor iç halkadır.
            context.Interceptors.TryAdd<BranchOperationTimeInterceptor>();
        }
    }
}
