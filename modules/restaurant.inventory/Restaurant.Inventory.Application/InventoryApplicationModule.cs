using Microsoft.Extensions.DependencyInjection;
using Restaurant.Order;
using Restaurant.Recipes;
using Restaurant.Shared.Core;
using Volo.Abp.Application;
using Volo.Abp.EventBus;
using Volo.Abp.Identity;
using Volo.Abp.Modularity;

namespace Restaurant.Inventory;

[DependsOn(
    typeof(InventoryDomainModule),
    typeof(InventoryApplicationContractsModule),
    typeof(RecipeDomainModule),
    typeof(SharedCoreModule),
    typeof(AbpDddApplicationModule),
    typeof(AbpIdentityDomainModule),
    typeof(AbpEventBusModule),
    // bkz. REST-264 - StockCountAppService artık IOrderAppService'i DEĞİL, Shared'ın sözleşmesini
    // (IOpenOrderCountProvider) enjekte ediyor; bu satır SADECE OrderFeatures.GroupName sabiti
    // (feature-check, bkz. REST-260/262) için kalıyor - Recipe↔Inventory/Product→Recipe döngüleri
    // İLE AYNI şekilde bu tur KAPSAM DIŞI bırakıldı (REST-264 kararı).
    typeof(OrderApplicationContractsModule)
)]
public class InventoryApplicationModule : AbpModule
{
    public override void ConfigureServices(ServiceConfigurationContext context)
    {
        // Hesaplanmış alanlar için bkz. Mappers/InventoryMapsterRegister - assembly taranarak
        // otomatik uygulanır, burada tek tek kaydetmeye gerek yok.
        context.Services.AddMapsterObjectMapper<InventoryApplicationModule>();
    }
}
