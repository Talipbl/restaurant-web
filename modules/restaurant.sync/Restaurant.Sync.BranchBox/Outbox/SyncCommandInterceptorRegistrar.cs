using System.Reflection;
using System.Linq;
using Restaurant.Shared.Sync;
using Volo.Abp.DependencyInjection;
using Volo.Abp.DynamicProxy;

namespace Restaurant.Sync.Outbox;

public static class SyncCommandInterceptorRegistrar
{
    public static void RegisterIfNeeded(IOnServiceRegistredContext context)
    {
        if (context.ImplementationType
            .GetMethods(BindingFlags.Instance | BindingFlags.Public)
            .Any(method => method.GetCustomAttribute<SyncCommandAttribute>(inherit: true) != null ||
                           method.GetCustomAttribute<BranchOperationAttribute>(inherit: true) != null))
        {
            // UoW registrar'ı ABP'nin PreConfigure aşamasında daha önce eklendiğinden UoW dış,
            // bu interceptor iç halkadır; kayıt outer transaction tamamlanmadan yazılır.
            context.Interceptors.TryAdd<SyncCommandInterceptor>();
        }
    }
}
