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
/// Bu modülün VAR OLMASI şart, sadece düzen için değil: ABP, DbContext tiplerini **modül
/// assembly'lerini tarayarak** konteynere kaydeder. REST-278'de `WebDbContext` host projesinden
/// buraya taşınınca bu assembly modül grafiğinde olmadığı için taranmadı ve `WebDbContext`
/// KAYITSIZ kaldı. Sonuçları sessizdi ve iki tanesi ciddiydi:
///
/// <list type="bullet">
/// <item>`--migrate-database` şema göçünü yapamadı (`ComponentNotRegistered`).</item>
/// <item>`[ReplaceDbContext]` devre dışı kaldı: modül arayüzleri tek `WebDbContext` yerine kendi
/// ayrı context'lerine düştü — yani "tek DbContext, tek migration seti" kararı fiilen bozuldu.</item>
/// </list>
///
/// Bu yüzden bu modülü referanslayan her host (`Restaurant.Web`, `Restaurant.BranchBox`)
/// onu <c>DependsOn</c> ile bildirmek zorundadır.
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
