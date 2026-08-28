using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using Restaurant.Order;
using Restaurant.Products;
using Restaurant.Shared.Core;
using Restaurant.Shared.Features;
using Volo.Abp.Application;
using Volo.Abp.Identity;
using Volo.Abp.Modularity;
using Volo.Abp.SettingManagement;

namespace Restaurant.Shared;

[DependsOn(
    typeof(SharedDomainModule),
    typeof(SharedApplicationContractsModule),
    typeof(SharedCoreModule),
    typeof(AbpDddApplicationModule),
    typeof(AbpSettingManagementApplicationModule),
    // bkz. REST-264 - BusinessDayAppService.CloseAsync'in açık adisyon kontrolü artık Order'ı DEĞİL,
    // Shared'ın kendi IOpenOrderCountProvider sözleşmesini kullanıyor (bkz. IOpenOrderCountProvider
    // sınıf üstü açıklaması) - bu satır o gerekçeyle KALMIYOR. Hâlâ gerekli çünkü: CashSessionAppService
    // (GetCashSessionPaymentSummaryAsync), SalesReportAppService/KitchenPerformanceAppService/
    // DayEndReportGenerator (IOrderReportQueryService + Order.Dtos, bkz. REST-263) hâlâ Order'ın
    // sözleşmelerine doğrudan bağımlı - bunlar bu turun (REST-264) KAPSAMI DIŞINDA.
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

        // bkz. REST-265/MaxUserCountValidator sınıf üstü açıklaması - ABP'nin conventional
        // registration'ı ASP.NET Core Identity'nin (üçüncü taraf, ABP dışı) IUserValidator<> gibi
        // generic arayüzlerini HER ZAMAN yakalamayabiliyor (bkz. IBranchOperationGuard/IBusinessDayGuard
        // İLE AYNI "adı sonek kuralına uymuyor" gerekçesi) - açıkça kaydedilir.
        context.Services.AddTransient<IUserValidator<IdentityUser>, MaxUserCountValidator>();
    }
}
