using Restaurant.Inventory.EntityFrameworkCore;
using Restaurant.Order.EntityFrameworkCore;
using Restaurant.Products.EntityFrameworkCore;
using Restaurant.Recipes.EntityFrameworkCore;
using Restaurant.Devices.EntityFrameworkCore;
using Restaurant.Sync.EntityFrameworkCore;
using Restaurant.Shared.EntityFrameworkCore;
using Volo.Abp.EntityFrameworkCore;
using Volo.Abp.Modularity;

namespace Restaurant.Persistence.Data;

/// <summary>
/// `WebDbContext` ve migration setini taşıyan projenin ABP modülü.
///
/// Bu modülün VAR OLMASI şarttır: ABP DbContext tiplerini **modül assembly'lerini tarayarak** kaydeder.
/// Assembly modül grafiğinde olmazsa `WebDbContext` KAYITSIZ kalır: `--migrate-database` çalışmaz
/// (`ComponentNotRegistered`) ve `[ReplaceDbContext]` devre dışı kalır, modüller kendi ayrı
/// context'lerine düşer. Bu yüzden her host (`Restaurant.Web`, `Restaurant.BranchBox`) bu modülü
/// <c>DependsOn</c> ile bildirmek zorundadır.
/// </summary>
[DependsOn(
    typeof(AbpEntityFrameworkCoreModule),
    typeof(SharedEntityFrameworkCoreModule),
    typeof(DevicesEntityFrameworkCoreModule),
    typeof(SyncEntityFrameworkCoreModule),
    typeof(ProductEntityFrameworkCoreModule),
    typeof(RecipeEntityFrameworkCoreModule),
    typeof(InventoryEntityFrameworkCoreModule),
    typeof(OrderEntityFrameworkCoreModule)
)]
public class PersistenceModule : AbpModule
{
}
