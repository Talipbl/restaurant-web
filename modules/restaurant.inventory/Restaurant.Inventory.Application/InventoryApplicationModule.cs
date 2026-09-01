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
    // StockCountAppService artık IOrderAppService yerine Shared sözleşmesini kullanır.
    // Bu satır yalnızca OrderFeatures.GroupName sabiti için kalır; bu tur kapsam dışı bırakıldı.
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
