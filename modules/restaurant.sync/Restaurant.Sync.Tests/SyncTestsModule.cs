using System;
using System.IO;
using Microsoft.AspNetCore.Builder;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Restaurant.Devices.EntityFrameworkCore;
using Restaurant.Inventory;
using Restaurant.Inventory.EntityFrameworkCore;
using Restaurant.Order.EntityFrameworkCore;
using Restaurant.Products.EntityFrameworkCore;
using Restaurant.Recipes;
using Restaurant.Recipes.EntityFrameworkCore;
using Restaurant.Shared.EntityFrameworkCore;
using Restaurant.Shared.Organizations;
using Restaurant.Sync.EntityFrameworkCore;
using Volo.Abp;
using Volo.Abp.AspNetCore.Mvc;
using Volo.Abp.AspNetCore.TestBase;
using Volo.Abp.BackgroundJobs;
using Volo.Abp.BlobStoring;
using Volo.Abp.BlobStoring.FileSystem;
using Volo.Abp.Caching;
using Volo.Abp.Data;
using Volo.Abp.DistributedLocking;
using Volo.Abp.EntityFrameworkCore;
using Volo.Abp.EntityFrameworkCore.Sqlite;
using Volo.Abp.EventBus;
using Volo.Abp.Identity;
using Volo.Abp.Identity.EntityFrameworkCore;
using Volo.Abp.Modularity;
using Volo.Abp.PermissionManagement;
using Volo.Abp.PermissionManagement.EntityFrameworkCore;
using Volo.Abp.FeatureManagement;
using Volo.Abp.FeatureManagement.EntityFrameworkCore;
using Volo.Abp.SettingManagement;
using Volo.Abp.SettingManagement.EntityFrameworkCore;
using Volo.Abp.TenantManagement.EntityFrameworkCore;
using Volo.Abp.Uow;
using Restaurant.Sync.Outbox;
using Restaurant.Sync.Tests.Outbox;

namespace Restaurant.Sync.Tests;

/// <summary>
/// Katalog senkronu testlerinin host'u.
///
/// Snapshot dört modülün verisini birleştirdiği için testin dördünün de şemasını kurması
/// gerekiyor: katalog Product'ta, masa Order'da, kutu kaydı Device'ta, şube Shared'da.
/// Bu, senkronun modüller üstü olduğunun test tarafındaki karşılığı.
/// </summary>
[DependsOn(
    typeof(SyncApplicationModule),
    // Sync controller'ları rotalanır: kaldırılan bir ucun 404'ü ancak komşu uç bulunurken anlamlıdır.
    typeof(SyncHttpApiModule),
    // Kutu tarafı (applier, senkron servisi) da aynı host'ta doğrulanıyor; worker'ın kendisi
    // BİLEREK kaydedilmiyor - arka planda dönen bir döngü testlerin verisini altlarından çeker.
    typeof(SyncBranchBoxModule),
    typeof(SyncEntityFrameworkCoreModule),
    typeof(ProductEntityFrameworkCoreModule),
    typeof(OrderEntityFrameworkCoreModule),
    typeof(DevicesEntityFrameworkCoreModule),
    typeof(SharedEntityFrameworkCoreModule),
    typeof(InventoryApplicationModule),
    typeof(InventoryEntityFrameworkCoreModule),
    typeof(RecipeEntityFrameworkCoreModule),
    // Reçete özelliğinin tanımı: yoksa özellik tanımsız sayılır ve satış tüketimi reçeteyi hiç
    // çözmez (bulut ve kutu host'unda RecipeApplicationModule bunu yükler).
    typeof(RecipeApplicationContractsModule),
    // Kimlik kanalı kullanıcı, rol, şube ataması ve izin kaydı okuyup yazıyor;
    // bunların şeması ABP'nin kendi modüllerinde.
    typeof(AbpIdentityEntityFrameworkCoreModule),
    typeof(AbpPermissionManagementEntityFrameworkCoreModule),
    // Tenant/Settings/Features bölümleri ABP tablolarından üretiliyor.
    typeof(AbpSettingManagementEntityFrameworkCoreModule),
    typeof(AbpFeatureManagementEntityFrameworkCoreModule),
    typeof(AbpTenantManagementEntityFrameworkCoreModule),
    typeof(AbpAspNetCoreTestBaseModule),
    typeof(AbpAspNetCoreMvcModule),
    typeof(AbpEntityFrameworkCoreSqliteModule),
    typeof(AbpEventBusModule),
    typeof(AbpCachingModule),
    typeof(AbpDistributedLockingAbstractionsModule),
    typeof(AbpBlobStoringFileSystemModule),
    typeof(AbpBackgroundJobsModule)
)]
public class SyncTestsModule : AbpModule
{
    /// <summary>
    /// Device.Tests'teki aynı desen: adlandırılmış, shared-cache SQLite in-memory veritabanı.
    /// Ad her uygulama örneğinde benzersiz üretilir; sabit ad kullanıldığında bir test sınıfının
    /// veritabanı sonraki sınıfın host'u kalkarken hâlâ yaşıyor oluyor ve <c>CreateTables()</c>
    /// "table already exists" ile patlıyor.
    /// </summary>
    private readonly string _connectionString =
        $"Data Source=RestaurantSyncTestsDb_{Guid.NewGuid():N};Mode=Memory;Cache=Shared";

    private SqliteConnection? _keepAliveConnection;
    private string? _blobDirectory;
    private string? _stagingDirectory;

    public override void PreConfigureServices(ServiceConfigurationContext context)
    {
        PreConfigure<AbpSqliteOptions>(x => x.BusyTimeout = null);
    }

    public override void ConfigureServices(ServiceConfigurationContext context)
    {
        context.Services.AddAlwaysAllowAuthorization();

        // Mal kabul maliyet yeniden hesabını kuyruğa bırakır; testte kuyruk yeter, iş çalıştırılmaz.
        Configure<AbpBackgroundJobOptions>(options => options.IsJobExecutionEnabled = false);

        // Yalnız günlüğe yazılan davranışları kanıtlamak için (bkz. CapturedLogs).
        context.Services.AddSingleton<CapturedLogs>();
        context.Services.AddSingleton<Microsoft.Extensions.Logging.ILoggerProvider, CapturingLoggerProvider>();

        // Bootstrap chunk'ları blob olarak yazılıyor. Üretimde veritabanı blob'u
        // kullanılıyor; testte dosya sistemi yeterli ve hızlı. Klasör her koşuda benzersiz:
        // paralel çalışan test sınıfları birbirinin chunk'ını okumamalı.
        _blobDirectory = Path.Combine(Path.GetTempPath(), "restaurant-sync-tests", Guid.NewGuid().ToString("N"));

        // Kutu paket bölümlerini diske indirir (BootstrapSectionStaging); blob klasörüyle aynı gerekçe.
        _stagingDirectory = Path.Combine(Path.GetTempPath(), "restaurant-sync-tests-staging", Guid.NewGuid().ToString("N"));

        // ABP statik setting/feature tanımlarını başlangıçta arka planda veritabanına yazar; test
        // host'unda bu iş testlerin verisiyle yarışır ve bootstrap testlerinin sınadığı bir şey değil.
        Configure<SettingManagementOptions>(options =>
        {
            options.IsDynamicSettingStoreEnabled = false;
            options.SaveStaticSettingsToDatabase = false;
        });
        Configure<FeatureManagementOptions>(options =>
        {
            options.IsDynamicFeatureStoreEnabled = false;
            options.SaveStaticFeaturesToDatabase = false;
        });

        Configure<AbpBlobStoringOptions>(options =>
        {
            options.Containers.ConfigureAll((_, container) =>
            {
                container.UseFileSystem(fileSystem => fileSystem.BasePath = _blobDirectory);
            });
        });

        _keepAliveConnection = CreateDatabaseAndGetKeepAliveConnection();

        context.Services.AddAbpDbContext<ProductDbContext>(o => o.AddDefaultRepositories(includeAllEntities: true));
        context.Services.AddAbpDbContext<OrderDbContext>(o => o.AddDefaultRepositories(includeAllEntities: true));
        context.Services.AddAbpDbContext<DevicesDbContext>(o => o.AddDefaultRepositories(includeAllEntities: true));
        context.Services.AddAbpDbContext<SharedDbContext>(o => o.AddDefaultRepositories(includeAllEntities: true));
        context.Services.AddAbpDbContext<InventoryDbContext>(o => o.AddDefaultRepositories(includeAllEntities: true));
        context.Services.AddAbpDbContext<RecipeDbContext>(o => o.AddDefaultRepositories(includeAllEntities: true));
        context.Services.AddAbpDbContext<SyncDbContext>(o => o.AddDefaultRepositories(includeAllEntities: true));
        context.Services.AddAbpDbContext<IdentityDbContext>(o => o.AddDefaultRepositories(includeAllEntities: true));
        context.Services.AddAbpDbContext<PermissionManagementDbContext>(o => o.AddDefaultRepositories(includeAllEntities: true));
        context.Services.AddAbpDbContext<SettingManagementDbContext>(o => o.AddDefaultRepositories(includeAllEntities: true));
        context.Services.AddAbpDbContext<FeatureManagementDbContext>(o => o.AddDefaultRepositories(includeAllEntities: true));
        context.Services.AddAbpDbContext<TenantManagementDbContext>(o => o.AddDefaultRepositories(includeAllEntities: true));

        Configure<AbpDbContextOptions>(options =>
        {
            options.PreConfigure<ProductDbContext>(o => o.DbContextOptions.UseSqlite(_connectionString));
            options.Configure<ProductDbContext>(o => o.DbContextOptions.UseSqlite(_connectionString));
            options.PreConfigure<OrderDbContext>(o => o.DbContextOptions.UseSqlite(_connectionString));
            options.Configure<OrderDbContext>(o => o.DbContextOptions.UseSqlite(_connectionString));
            options.PreConfigure<DevicesDbContext>(o => o.DbContextOptions.UseSqlite(_connectionString));
            options.Configure<DevicesDbContext>(o => o.DbContextOptions.UseSqlite(_connectionString));
            options.PreConfigure<SharedDbContext>(o => o.DbContextOptions.UseSqlite(_connectionString));
            options.Configure<SharedDbContext>(o => o.DbContextOptions.UseSqlite(_connectionString));
            options.PreConfigure<InventoryDbContext>(o => o.DbContextOptions.UseSqlite(_connectionString));
            options.Configure<InventoryDbContext>(o => o.DbContextOptions.UseSqlite(_connectionString));
            options.PreConfigure<RecipeDbContext>(o => o.DbContextOptions.UseSqlite(_connectionString));
            options.Configure<RecipeDbContext>(o => o.DbContextOptions.UseSqlite(_connectionString));
            options.PreConfigure<SyncDbContext>(o => o.DbContextOptions.UseSqlite(_connectionString));
            options.Configure<SyncDbContext>(o => o.DbContextOptions.UseSqlite(_connectionString));
            options.PreConfigure<IdentityDbContext>(o => o.DbContextOptions.UseSqlite(_connectionString));
            options.Configure<IdentityDbContext>(o => o.DbContextOptions.UseSqlite(_connectionString));
            options.PreConfigure<PermissionManagementDbContext>(o => o.DbContextOptions.UseSqlite(_connectionString));
            options.Configure<PermissionManagementDbContext>(o => o.DbContextOptions.UseSqlite(_connectionString));
            options.PreConfigure<SettingManagementDbContext>(o => o.DbContextOptions.UseSqlite(_connectionString));
            options.Configure<SettingManagementDbContext>(o => o.DbContextOptions.UseSqlite(_connectionString));
            options.PreConfigure<FeatureManagementDbContext>(o => o.DbContextOptions.UseSqlite(_connectionString));
            options.Configure<FeatureManagementDbContext>(o => o.DbContextOptions.UseSqlite(_connectionString));
            options.PreConfigure<TenantManagementDbContext>(o => o.DbContextOptions.UseSqlite(_connectionString));
            options.Configure<TenantManagementDbContext>(o => o.DbContextOptions.UseSqlite(_connectionString));

            options.Configure(o => o.DbContextOptions.UseSqlite(_connectionString));
        });

        context.Services.AddAlwaysDisableUnitOfWorkTransaction();

        // Kutu tarafı servisleri (sürüm sağlayıcı, senkron servisi) şubeyi ayardan okur; kutu
        // host'unda bunu BranchBoxModule dolduruyor.
        Configure<Runtime.CatalogSyncOptions>(options =>
        {
            options.TenantId = null;
            options.OrganizationUnitId = SyncTestData.BranchId;
            options.CloudBaseUrl = "https://sync.test";
        });

        Configure<Runtime.IdentitySyncOptions>(options =>
        {
            options.TenantId = null;
            options.OrganizationUnitId = SyncTestData.BranchId;

            // Orkestratör kimlik kanalını SONUNA kadar koşturuyor; kanal
            // yapılandırılmamış sayılırsa tur hiç çalışmaz ve test yanlış sebeple yeşil olur.
            options.CloudBaseUrl = "https://sync.test";
        });

        // Tam ad: test projesinin kendi "Bootstrap" klasör namespace'i aynı adı taşıyor ve
        // kısa yazım onu seçiyor.
        Configure<Restaurant.Sync.Bootstrap.BootstrapSyncOptions>(options =>
        {
            options.TenantId = null;
            options.OrganizationUnitId = SyncTestData.BranchId;
            options.CloudBaseUrl = "https://sync.test";
            options.StagingDirectory = _stagingDirectory;
        });

        // Kutunun kalıcı kimliği ve kimlik kanalının bulut ucu: ikisi de test ikiziyle
        // değiştiriliyor (gerçekleri dosya sistemi ve HTTP ister).
        context.Services.AddSingleton<Bootstrap.FakeBranchBoxIdentityStore>();
        context.Services.Replace(ServiceDescriptor.Singleton<Devices.Identity.IBranchBoxIdentityStore>(
            serviceProvider => serviceProvider.GetRequiredService<Bootstrap.FakeBranchBoxIdentityStore>()));

        context.Services.AddSingleton<Bootstrap.FakeIdentitySyncClient>();
        context.Services.Replace(ServiceDescriptor.Singleton<Runtime.IIdentitySyncClient>(
            serviceProvider => serviceProvider.GetRequiredService<Bootstrap.FakeIdentitySyncClient>()));

        context.Services.AddSingleton<Bootstrap.FakeCatalogSyncClient>();
        context.Services.Replace(ServiceDescriptor.Singleton<Runtime.ICatalogSyncClient>(
            serviceProvider => serviceProvider.GetRequiredService<Bootstrap.FakeCatalogSyncClient>()));

        // Yapılandırma kanalı; kutu tarafı ayna davranışı burada doğrulanıyor.
        Configure<Runtime.ConfigurationSyncOptions>(options =>
        {
            options.TenantId = null;
            options.OrganizationUnitId = SyncTestData.BranchId;
            options.CloudBaseUrl = "https://sync.test";
        });

        context.Services.AddSingleton<ConfigurationSync.FakeConfigurationSyncClient>();
        context.Services.Replace(ServiceDescriptor.Singleton<Runtime.IConfigurationSyncClient>(
            serviceProvider => serviceProvider.GetRequiredService<ConfigurationSync.FakeConfigurationSyncClient>()));

        // Reçete/tanım kanalı; HTTP yerine kontrollü parça cevapları kullanılır.
        Configure<Runtime.DefinitionSyncOptions>(options =>
        {
            options.TenantId = null;
            options.OrganizationUnitId = SyncTestData.BranchId;
            options.CloudBaseUrl = "https://sync.test";
        });

        context.Services.AddSingleton<DefinitionSync.FakeDefinitionSyncClient>();
        context.Services.Replace(ServiceDescriptor.Singleton<Runtime.IDefinitionSyncClient>(
            serviceProvider => serviceProvider.GetRequiredService<DefinitionSync.FakeDefinitionSyncClient>()));

        // Kutunun yazılım sürümü testte kontrol edilir: sürüm değişince tam eşitleme sınanır.
        context.Services.AddSingleton<Protocol.FakeBranchBoxSoftwareVersionProvider>();
        context.Services.Replace(ServiceDescriptor.Singleton<Runtime.IBranchBoxSoftwareVersionProvider>(
            serviceProvider => serviceProvider.GetRequiredService<Protocol.FakeBranchBoxSoftwareVersionProvider>()));

        Configure<SyncCommandOptions>(options =>
        {
            options.Enabled = true;
            options.TenantId = null;
            options.OrganizationUnitId = SyncTestData.BranchId;
            options.CloudBaseUrl = "https://sync.test";
            options.BaseRetryDelay = TimeSpan.Zero;
            options.LeaseDuration = TimeSpan.FromSeconds(1);
            options.MaxAttempts = 3;
            options.MaxCommandsPerRun = 100;
        });

        context.Services.AddTransient<Products.Services.IDepartmentAppService, Events.Capture.FakeDepartmentAppService>();

        context.Services.AddSingleton<ShiftableBranchBoxClock>();
        context.Services.Replace(ServiceDescriptor.Singleton<IBranchBoxClock>(serviceProvider =>
            serviceProvider.GetRequiredService<ShiftableBranchBoxClock>()));

        context.Services.AddSingleton<Events.Dispatch.FakeSyncEventClient>();
        context.Services.Replace(ServiceDescriptor.Singleton<Restaurant.Sync.Events.ISyncEventClient>(serviceProvider =>
            serviceProvider.GetRequiredService<Events.Dispatch.FakeSyncEventClient>()));

        // Şube filtresi varsayılan KAPALI; izolasyonu doğrulayan testler kendi içinde açar.
        // Senkron servisinin kendisi zaten şube daraltmasını açık Where ile yapıyor.
        Configure<AbpDataFilterOptions>(options =>
        {
            options.DefaultStates[typeof(IMultiOrganizationUnit)] = new DataFilterState(isEnabled: false);
        });
    }

    public override void OnApplicationInitialization(ApplicationInitializationContext context)
    {
        var app = context.GetApplicationBuilder();

        app.UseCorrelationId();
        app.UseAbpRequestLocalization();
        app.UseRouting();
        app.UseUnitOfWork();
        app.UseConfiguredEndpoints();
    }

    public override void OnApplicationShutdown(ApplicationShutdownContext context)
    {
        _keepAliveConnection?.Dispose();

        // Geçici chunk klasörünü bırakma: her koşu benzersiz bir klasör açtığı için temizlenmezse
        // temp dizini koşu başına birikir.
        TryDeleteDirectory(_blobDirectory);
        TryDeleteDirectory(_stagingDirectory);
    }

    private static void TryDeleteDirectory(string? directory)
    {
        if (directory == null || !Directory.Exists(directory))
        {
            return;
        }

        try
        {
            Directory.Delete(directory, recursive: true);
        }
        catch (IOException)
        {
            // Dosya kilidi kapanışı engellemesin; temp klasörü işletim sistemi temizler.
        }
    }

    private SqliteConnection CreateDatabaseAndGetKeepAliveConnection()
    {
        var keepAlive = new SqliteConnection(_connectionString);
        keepAlive.Open();

        using (var schemaConnection = new SqliteConnection(_connectionString))
        {
            schemaConnection.Open();

            var command = schemaConnection.CreateCommand();
            command.CommandText = "PRAGMA foreign_keys = OFF;";
            command.ExecuteNonQuery();

            new ProductDbContext(
                new DbContextOptionsBuilder<ProductDbContext>().UseSqlite(schemaConnection).Options
            ).GetService<IRelationalDatabaseCreator>().CreateTables();

            new OrderDbContext(
                new DbContextOptionsBuilder<OrderDbContext>().UseSqlite(schemaConnection).Options
            ).GetService<IRelationalDatabaseCreator>().CreateTables();

            new DevicesDbContext(
                new DbContextOptionsBuilder<DevicesDbContext>().UseSqlite(schemaConnection).Options
            ).GetService<IRelationalDatabaseCreator>().CreateTables();

            new SharedDbContext(
                new DbContextOptionsBuilder<SharedDbContext>().UseSqlite(schemaConnection).Options
            ).GetService<IRelationalDatabaseCreator>().CreateTables();

            new InventoryDbContext(
                new DbContextOptionsBuilder<InventoryDbContext>().UseSqlite(schemaConnection).Options
            ).GetService<IRelationalDatabaseCreator>().CreateTables();

            new RecipeDbContext(
                new DbContextOptionsBuilder<RecipeDbContext>().UseSqlite(schemaConnection).Options
            ).GetService<IRelationalDatabaseCreator>().CreateTables();

            new SyncDbContext(
                new DbContextOptionsBuilder<SyncDbContext>().UseSqlite(schemaConnection).Options
            ).GetService<IRelationalDatabaseCreator>().CreateTables();

            // SettingManagementDbContext için CreateTables BİLEREK yok: SharedDbContext
            // ConfigureSettingManagement() çağırıyor ve Setting tablolarını yukarıda aynı bağlantıda
            // üretiyor. CreateTables modelin TAMAMI için betik ürettiğinden ikinci çağrı
            // "table already exists" ile patlar (Identity için aşağıdaki aynı gerekçe).

            new FeatureManagementDbContext(
                new DbContextOptionsBuilder<FeatureManagementDbContext>().UseSqlite(schemaConnection).Options
            ).GetService<IRelationalDatabaseCreator>().CreateTables();

            new TenantManagementDbContext(
                new DbContextOptionsBuilder<TenantManagementDbContext>().UseSqlite(schemaConnection).Options
            ).GetService<IRelationalDatabaseCreator>().CreateTables();

            // IdentityDbContext'in tabloları BURADA kurulmaz: SharedDbContext zaten
            // ConfigureIdentity() çağırıyor ve aynı bağlantıda o tabloları üretiyor. İkinci kez
            // kurmak "table AbpClaimTypes already exists" ile patlar. Context yine de kayıtlı;
            // gerekli olan tablo değil, IIdentityDbContext'in çözümlenebilmesi.
            new PermissionManagementDbContext(
                new DbContextOptionsBuilder<PermissionManagementDbContext>().UseSqlite(schemaConnection).Options
            ).GetService<IRelationalDatabaseCreator>().CreateTables();
        }

        return keepAlive;
    }
}
