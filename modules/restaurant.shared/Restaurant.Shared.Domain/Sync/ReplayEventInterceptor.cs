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

        // Başlangıç paketi uygulanırken ve bulut kutudan gelen durumu yansıtırken de fiziksel etkiler
        // bastırılır: geçmiş ya da başka yerde oluşmuş bir siparişi yazmak mutfağa fiş bastırmamalı,
        // stok tüketmemeli, buluta komut göndermemelidir. Sınıflandırma AYNI (ReplayBehavior);
        // yalnızca onu tetikleyen bağlam üç tane - ikinci bir attribute, aynı handler için iki
        // cevabın zamanla ayrışması olurdu.
        var isReconstructing = ReplayContext.Operation != null || BootstrapImportScope.IsImporting ||
                               SyncProjectionScope.IsProjecting;

        return isReconstructing && invocation.Method.Name == "HandleEventAsync"
            && behavior?.Behavior == ReplayBehavior.SuppressExternalEffect
            ? Task.CompletedTask : invocation.ProceedAsync();
    }
}
