using Microsoft.Extensions.DependencyInjection;
using System;
using System.Threading.Tasks;
using Volo.Abp;
using Volo.Abp.BackgroundWorkers;
using Volo.Abp.Modularity;

namespace Restaurant.Devices.Certificates
{
    /// <summary>
    /// bkz. REST-331 Faz 4 - kutu LAN sertifikasının bulut altyapısı. Yalnız <c>Restaurant.Web</c>
    /// bağımlanır; kutuya girerse kutu kendi kendine sertifika vermeye çalışırdı.
    /// </summary>
    [DependsOn(
        typeof(DevicesDomainModule),
        typeof(AbpBackgroundWorkersModule)
    )]
    public class DevicesCertificatesModule : AbpModule
    {
        public override void ConfigureServices(ServiceConfigurationContext context)
        {
            var configuration = context.Services.GetConfiguration();
            Configure<BranchBoxAcmeOptions>(configuration.GetSection(BranchBoxAcmeOptions.SectionName));
            Configure<BranchBoxCloudflareOptions>(configuration.GetSection(BranchBoxCloudflareOptions.SectionName));

            context.Services.AddHttpClient(Acme.AcmeBranchBoxCertificateIssuer.HttpClientName, client =>
            {
                client.Timeout = TimeSpan.FromSeconds(30);
                client.DefaultRequestHeaders.UserAgent.ParseAdd("Restaurant.BranchBox.Certificates/1.0");
            });

            context.Services.AddHttpClient(Cloudflare.CloudflareDnsClient.HttpClientName, client =>
            {
                client.Timeout = TimeSpan.FromSeconds(30);
            });
        }

        public override async Task OnApplicationInitializationAsync(ApplicationInitializationContext context)
        {
            await context.AddBackgroundWorkerAsync<BranchBoxCertificateIssuanceWorker>();
        }
    }
}
