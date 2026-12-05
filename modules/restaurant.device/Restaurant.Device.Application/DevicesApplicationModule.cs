using Microsoft.Extensions.DependencyInjection;
using Restaurant.Devices.Certificates;
using Restaurant.Devices.Rollout;
using Restaurant.Shared.Core;
using Volo.Abp.Application;
using Volo.Abp.BlobStoring;
using Volo.Abp.Identity;
using Volo.Abp.Modularity;

namespace Restaurant.Devices;

[DependsOn(
    typeof(DevicesDomainModule),
    typeof(DevicesApplicationContractsModule),
    typeof(SharedCoreModule),
    typeof(AbpDddApplicationModule),
    typeof(AbpIdentityDomainModule),
    typeof(AbpBlobStoringModule)
)]
public class DevicesApplicationModule : AbpModule
{
    public override void ConfigureServices(ServiceConfigurationContext context)
    {
        // Eşlemeler bire bir; Mapster convention'ına güveniliyor, tanım yazılmıyor.
        context.Services.AddMapsterObjectMapper<DevicesApplicationModule>();

        // Doğrulama anahtarlarının yeri yapılandırmadan gelir.
        Configure<BranchBoxReleaseOptions>(
            context.Services.GetConfiguration().GetSection(BranchBoxReleaseOptions.SectionName));

        // Kutu adlarının bölgesi. Kutuda boş kalır; uç yalnız bulutta map'lenir.
        Configure<BranchBoxCertificateOptions>(
            context.Services.GetConfiguration().GetSection(BranchBoxCertificateOptions.SectionName));

        // Release paketleri FİLONUN ortak malıdır. Kap kiracıya bağlı kalsaydı host'un yüklediği
        // paket host yolunda saklanır, kiracı bağlamında indiren kutu onu hiç bulamazdı.
        Configure<AbpBlobStoringOptions>(options =>
        {
            options.Containers.Configure<BranchBoxReleaseContainer>(container =>
            {
                container.IsMultiTenant = false;
            });
        });
    }

    public override void PostConfigureServices(ServiceConfigurationContext context)
    {
        // Kaba özel ayar verilince kap varsayılanın sağlayıcısını devralmıyor; host'un seçtiği
        // sağlayıcı (bulutta ve kutuda Database) burada açıkça kopyalanır.
        PostConfigure<AbpBlobStoringOptions>(options =>
        {
            var container = options.Containers.GetConfiguration<BranchBoxReleaseContainer>();
            container.ProviderType ??= options.Containers.GetConfiguration<DefaultContainer>().ProviderType;
        });
    }
}
