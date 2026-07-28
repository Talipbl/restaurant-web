using Microsoft.Extensions.DependencyInjection;
using Restaurant.Recipes;
using Restaurant.Shared.Core;
using Volo.Abp.Application;
using Volo.Abp.Identity;
using Volo.Abp.Modularity;

namespace Restaurant.Inventory;

[DependsOn(
    typeof(InventoryDomainModule),
    typeof(InventoryApplicationContractsModule),
    typeof(RecipeDomainModule),
    typeof(SharedCoreModule),
    typeof(AbpDddApplicationModule),
    typeof(AbpIdentityDomainModule)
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
