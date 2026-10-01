using Restaurant.Devices;
using Volo.Abp.Application;
using Volo.Abp.BlobStoring;
using Volo.Abp.Modularity;

namespace Restaurant.Sync;

[DependsOn(
    typeof(SyncApplicationContractsModule),
    typeof(SyncDomainModule),
    typeof(Restaurant.Order.OrderApplicationModule),
    typeof(Restaurant.Shared.SharedApplicationModule),
    typeof(Restaurant.Recipes.RecipeDomainModule),
    typeof(Restaurant.Inventory.InventoryDomainModule),
    typeof(AbpDddApplicationModule),
    // bkz. REST-319 - başlangıç paketinin chunk'ları blob olarak saklanır; hangi sağlayıcının
    // kullanılacağını host belirler (bulutta veritabanı blob'u, testlerde dosya sistemi).
    typeof(AbpBlobStoringModule),
    // Kutunun kimliğini BranchBoxManager doğruluyor; senkron kendi kimlik mekanizmasını
    // kurmaz - ikinci bir doğrulama yolu, ikinci bir güvenlik açığı yüzeyi demektir.
    typeof(DevicesDomainModule)
)]
public class SyncApplicationModule : AbpModule
{
}
