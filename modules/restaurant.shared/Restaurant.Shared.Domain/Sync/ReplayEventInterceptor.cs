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

        // bkz. REST-319 - başlangıç paketi uygulanırken de fiziksel etkiler bastırılır: geçmiş
        // bir siparişi yazmak mutfağa fiş bastırmamalı, stok tüketmemeli, buluta komut
        // göndermemelidir. Sınıflandırma AYNI (ReplayBehavior); yalnızca onu tetikleyen bağlam
        // iki tane - ikinci bir attribute, aynı handler için iki cevabın zamanla ayrışması olurdu.
        var isReconstructing = ReplayContext.Operation != null || BootstrapImportScope.IsImporting;

        return isReconstructing && invocation.Method.Name == "HandleEventAsync"
            && behavior?.Behavior == ReplayBehavior.SuppressExternalEffect
            ? Task.CompletedTask : invocation.ProceedAsync();
    }
}
