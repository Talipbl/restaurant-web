using Microsoft.Extensions.DependencyInjection;
using Restaurant.Shared.Organizations;
using Volo.Abp.Domain;
using Volo.Abp.Modularity;

namespace Restaurant.Shared;

[DependsOn(
    typeof(SharedDomainSharedModule),
    typeof(AbpDddDomainModule)
)]
public class SharedDomainModule : AbpModule
{
    public override void ConfigureServices(ServiceConfigurationContext context)
    {
        // bkz. REST-210 - ABP'nin conventional registration'ı bir arayüzü yalnızca sınıf adı o
        // arayüzün adıyla (I öneki hariç) BİTİYORSA otomatik kaydeder ("BranchOperationStateManager"
        // "BranchOperationGuard" ile bitmiyor) - bu yüzden IBranchOperationGuard'ı Order gibi dış
        // tüketicilerin enjekte edebilmesi için açıkça kaydedilmesi gerekiyor.
        context.Services.AddTransient<IBranchOperationGuard, BranchOperationStateManager>();

        // bkz. REST-215 - IBusinessDayGuard için AYNI gerekçe: "BusinessDayManager" adı
        // "BusinessDayGuard" ile bitmediğinden ABP'nin conventional registration'ı tarafından
        // otomatik eşleşmiyor.
        context.Services.AddTransient<IBusinessDayGuard, BusinessDayManager>();

        // bkz. REST-216 - ICashSessionGuard için AYNI gerekçe.
        context.Services.AddTransient<ICashSessionGuard, CashSessionManager>();
    }
}
