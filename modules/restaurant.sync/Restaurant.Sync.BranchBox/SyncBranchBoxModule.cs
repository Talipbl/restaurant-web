using Restaurant.Order.EntityFrameworkCore;
using Restaurant.Products.EntityFrameworkCore;
using Volo.Abp.Domain;
using Volo.Abp.Modularity;

namespace Restaurant.Sync;

/// <summary>
/// bkz. REST-296 - katalog senkronunun KUTU tarafı: bulut istemcisi, atomik uygulama, senkron
/// döngüsü ve katalog yaşı.
///
/// Ayrı bir proje olmasının gerekçesi <c>Restaurant.Device.BranchBox</c> ile aynı: bu kod
/// yalnızca kutunun sürecinde anlamlıdır. Bulut host'u kendi kendinden katalog çekmez;
/// modülü oraya yüklemek, bulutta hiç çalışmayacak bir arka plan döngüsünü bedava satın
/// almak olurdu.
///
/// Döngünün kendisi burada BAŞLATILMAZ; hosted service kaydı kutu host'unun kararıdır.
/// </summary>
[DependsOn(
    typeof(SyncDomainModule),
    typeof(SyncApplicationContractsModule),
    typeof(ProductEntityFrameworkCoreModule),
    // Masalar Order'da; ayrıca kutu, Order'ın katalog sürümü dikişini kendi sağlayıcısıyla
    // değiştiriyor (bkz. BranchBoxCatalogVersionProvider).
    typeof(OrderEntityFrameworkCoreModule),
    typeof(AbpDddDomainModule)
)]
public class SyncBranchBoxModule : AbpModule
{
}
