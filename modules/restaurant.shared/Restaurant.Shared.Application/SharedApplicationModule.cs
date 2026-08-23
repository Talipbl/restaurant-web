using Microsoft.Extensions.DependencyInjection;
using Restaurant.Order;
using Restaurant.Products;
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
    typeof(AbpSettingManagementApplicationModule),
    // bkz. REST-215 - BusinessDayAppService.CloseAsync'in açık adisyon kontrolü için (REST-208'deki
    // StockCountAppService->Order bağımlılığıyla AYNI desen).
    typeof(OrderApplicationContractsModule),
    // bkz. REST-219 - gün sonu (Z) raporunun departman kırılımı için IDepartmentAppService.
    typeof(ProductApplicationContractsModule)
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
