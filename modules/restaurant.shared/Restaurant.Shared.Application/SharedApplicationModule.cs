using Microsoft.Extensions.DependencyInjection;
using Restaurant.Shared.Core;
using Volo.Abp.Application;
using Volo.Abp.Modularity;
using Volo.Abp.SettingManagement;

namespace Restaurant.Shared;

[DependsOn(
    typeof(SharedDomainModule),
    typeof(SharedApplicationContractsModule),
    typeof(SharedCoreModule),
    typeof(AbpDddApplicationModule),
    typeof(AbpSettingManagementApplicationModule)
)]
public class SharedApplicationModule: AbpModule
{
    public override void ConfigureServices(ServiceConfigurationContext context)
    {
        // OrganizationUnit/IdentityUser -> DTO eşlemelerinin tamamı bire bir olduğu için
        // Mapster convention ile hallediyor; bu modülde hiçbir eşleme tanımı yok.
        context.Services.AddMapsterObjectMapper<SharedApplicationModule>();
    }
}
