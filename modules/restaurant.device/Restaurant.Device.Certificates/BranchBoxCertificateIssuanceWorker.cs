using Microsoft.Extensions.DependencyInjection;
using System;
using System.Threading.Tasks;
using Volo.Abp.BackgroundWorkers;
using Volo.Abp.DependencyInjection;
using Volo.Abp.Threading;

namespace Restaurant.Devices.Certificates
{
    /// <summary>
    /// bkz. REST-331 Faz 4 - sırası gelen sertifika taleplerini verir, A kayıtlarını günceller.
    /// Yalnız bulutta kayıtlıdır (<see cref="DevicesCertificatesModule"/>).
    /// </summary>
    public class BranchBoxCertificateIssuanceWorker : AsyncPeriodicBackgroundWorkerBase, ITransientDependency
    {
        public BranchBoxCertificateIssuanceWorker(AbpAsyncTimer timer, IServiceScopeFactory serviceScopeFactory)
            : base(timer, serviceScopeFactory)
        {
            Timer.Period = (int)TimeSpan.FromMinutes(1).TotalMilliseconds;
        }

        protected override async Task DoWorkAsync(PeriodicBackgroundWorkerContext workerContext)
        {
            await workerContext.ServiceProvider.GetRequiredService<BranchBoxCertificateManager>()
                .ProcessDueAsync(cancellationToken: workerContext.CancellationToken);
        }
    }
}
