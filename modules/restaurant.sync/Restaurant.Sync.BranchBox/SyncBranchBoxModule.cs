using Restaurant.Order.EntityFrameworkCore;
using Restaurant.Products.EntityFrameworkCore;
using Restaurant.Devices;
using Restaurant.Devices.Identity;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using System;
using System.Threading;
using System.Threading.Tasks;
using Volo.Abp.Domain;
using Volo.Abp.FeatureManagement;
using Volo.Abp.SettingManagement;
using Volo.Abp.Modularity;
using Restaurant.Sync.Events;
using Restaurant.Sync.Outbox;
using Volo.Abp.EntityFrameworkCore;
using Restaurant.Sync.Runtime;
using Restaurant.Inventory.EntityFrameworkCore;
using Restaurant.Recipes.EntityFrameworkCore;

namespace Restaurant.Sync;

/// <summary>
/// Katalog senkronunun KUTU tarafı: bulut istemcisi, atomik uygulama, senkron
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
    typeof(DevicesBranchBoxModule),
    typeof(ProductEntityFrameworkCoreModule),
    // Masalar Order'da; ayrıca kutu, Order'ın katalog sürümü dikişini kendi sağlayıcısıyla
    // değiştiriyor (bkz. BranchBoxCatalogVersionProvider).
    typeof(OrderEntityFrameworkCoreModule),
    typeof(InventoryEntityFrameworkCoreModule),
    typeof(RecipeEntityFrameworkCoreModule),
    // Yapılandırma aynası ayar ve feature değerlerini ISettingManager /
    // IFeatureManager üzerinden yazar (önbellek düşsün diye). Bağımlılık burada AÇIKÇA
    // yazılıyor: kutu host'u bu modülleri zaten alıyor, ama ayna bu projede yaşadığı için
    // sözleşmeyi burada ilan etmek gerek — aksi hâlde başka bir host'ta sessizce çözülemezdi.
    typeof(AbpSettingManagementDomainModule),
    typeof(AbpFeatureManagementDomainModule),
    typeof(AbpDddDomainModule)
)]
public class SyncBranchBoxModule : AbpModule
{
    public override void PreConfigureServices(ServiceConfigurationContext context)
    {
        context.Services.OnRegistered(BranchOperationTimeInterceptorRegistrar.RegisterIfNeeded);
    }

    public override void ConfigureServices(ServiceConfigurationContext context)
    {
        // Kutu host'u bunu şifreli dosya deposuyla değiştirir. Saf modül/test host'larında ise
        // provizyonlanmamış durum güvenli ve yan etkisizdir.
        context.Services.TryAddSingleton<IBranchBoxIdentityStore, UnprovisionedIdentityStore>();
        context.Services.TryAddTransient<IBranchBoxClock, SystemBranchBoxClock>();
        context.Services.TryAddSingleton<IBranchBoxSoftwareVersionProvider, UnknownSoftwareVersionProvider>();

        Configure<SyncEventSyncOptions>(context.Services.GetConfiguration().GetSection(SyncEventSyncOptions.SectionName));

        // Kutu yalnız kendi şubesinin stoğunu yazar; başka şubeye dokunan sonucu o şubenin yazarı uygular.
        Configure<Restaurant.Inventory.InventoryHostOptions>(options => options.IsBranchBox = true);

        // Olay yakalama bütün veritabanı bağlamlarına eklenir: yukarı akan aggregate'ler ayrı modül
        // bağlamlarında (sipariş, shared, envanter) kaydedilir. Yukarı akan aggregate'i olmayan
        // bağlamda yakalayıcı hiçbir şey yazmaz. Önyapılandırma olarak eklenir: host'un sağlayıcı
        // seçimini (SQL Server, testte SQLite) geçersiz kılmaz.
        Configure<AbpDbContextOptions>(options =>
        {
            options.PreConfigure(configuration =>
                configuration.DbContextOptions.AddInterceptors(
                    new SyncEventCaptureInterceptor(configuration.ServiceProvider)));
        });
    }

    /// <summary>Sürümü bilmeyen host için sabit değer: sürüm hiç değişmez, tam eşitleme yalnız ilk turda olur.</summary>
    private sealed class UnknownSoftwareVersionProvider : IBranchBoxSoftwareVersionProvider
    {
        public string Version => "unknown";
    }

    private sealed class UnprovisionedIdentityStore : IBranchBoxIdentityStore
    {
        public Task<BranchBoxIdentity?> ReadAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult<BranchBoxIdentity?>(null);

        public Task SaveAsync(BranchBoxIdentity identity, CancellationToken cancellationToken = default) =>
            throw new InvalidOperationException("Bu host BranchBox kimlik deposu yapılandırmadı.");

        public Task MarkRevokedAsync(DateTime revokedAt, CancellationToken cancellationToken = default) =>
            Task.CompletedTask;
    }
}
