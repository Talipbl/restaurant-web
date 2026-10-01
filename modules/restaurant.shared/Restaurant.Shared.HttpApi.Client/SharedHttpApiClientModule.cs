using Microsoft.Extensions.DependencyInjection;
using Volo.Abp.Http.Client;
using Volo.Abp.Modularity;
using Volo.Abp.VirtualFileSystem;

namespace Restaurant.Shared.HttpApi.Client
{
    [DependsOn(
        typeof(AbpHttpClientModule),
        typeof(SharedApplicationContractsModule),
        typeof(AbpVirtualFileSystemModule))]
    public class SharedHttpApiClientModule : AbpModule
    {
        public override void ConfigureServices(ServiceConfigurationContext context)
        {
            // Prepare for static client proxy generation
            context.Services.AddStaticHttpClientProxies(
                typeof(SharedApplicationContractsModule).Assembly
            );

            // Include the generated app-generate-proxy.json in the virtual file system
            Configure<AbpVirtualFileSystemOptions>(options =>
            {
                options.FileSets.AddEmbedded<SharedHttpApiClientModule>();
            });
        }
    }
}
