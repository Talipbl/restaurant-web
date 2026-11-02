using System;
using Microsoft.AspNetCore.Builder;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Restaurant.Devices.EntityFrameworkCore;
using Restaurant.Devices.Rollout;
using Restaurant.Devices.Runtime;
using Restaurant.Shared.EntityFrameworkCore;
using Restaurant.Shared.Organizations;
using Volo.Abp;
using Volo.Abp.AspNetCore.Mvc;
using Volo.Abp.AspNetCore.TestBase;
using Volo.Abp.BlobStoring;
using Volo.Abp.BlobStoring.FileSystem;
using Volo.Abp.Caching;
using Volo.Abp.Data;
using Volo.Abp.DistributedLocking;
using Volo.Abp.EntityFrameworkCore;
using Volo.Abp.EntityFrameworkCore.Sqlite;
using Volo.Abp.EventBus;
using Volo.Abp.Modularity;
using Volo.Abp.Uow;

namespace Restaurant.Devices.Tests;

[DependsOn(
    typeof(DevicesApplicationModule),
    // Route sözleşme testleri fiilî route tablosunu okur; uygulama parçası
    // kaydı bu modülün PreConfigureServices'inde (yoksa uçlar test host'unda hiç görünmez).
    typeof(DevicesHttpApiModule),
    typeof(DevicesBranchBoxModule),
    typeof(DevicesEntityFrameworkCoreModule),
    typeof(SharedEntityFrameworkCoreModule),
    typeof(AbpAspNetCoreTestBaseModule),
    typeof(AbpAspNetCoreMvcModule),
    typeof(AbpEntityFrameworkCoreSqliteModule),
    typeof(AbpEventBusModule),
    typeof(AbpCachingModule),
    typeof(AbpDistributedLockingAbstractionsModule),
    typeof(AbpBlobStoringFileSystemModule)
)]
[AdditionalAssembly(typeof(DevicesApplicationContractsModule))]
public class DevicesTestsModule : AbpModule
{
    /// <summary>
    /// Adlandırılmış, shared-cache SQLite in-memory veritabanı: her DbContext kendi bağlantısını
    /// açar (iç içe transaction hatasını önlemek için), hepsi aynı mantıksal veriye bakar, ve süreç
    /// boyunca en az bir bağlantı açık kalmalıdır — bunu <see cref="_keepAliveConnection"/> sağlar.
    ///
    /// Ad her uygulama örneğinde BENZERSİZ üretilir. Sabit bir ad kullanıldığında bir test
    /// sınıfının veritabanı, sonraki sınıfın host'u ayağa kalkarken hâlâ yaşıyor oluyor ve
    /// <c>CreateTables()</c> "table already exists" ile patlıyordu. Benzersiz ad, sınıflar arası
    /// sızıntıyı imkânsız kılar.
    /// </summary>
    private readonly string _connectionString =
        $"Data Source=RestaurantDevicesTestsDb_{Guid.NewGuid():N};Mode=Memory;Cache=Shared";

    private SqliteConnection? _keepAliveConnection;

    /// <summary>
    /// Release paketlerinin blob'ları ve paket doğrulama anahtarları için uygulama
    /// başına geçici klasör. Testler anahtarı <see cref="BranchBoxReleaseOptions.SigningKeysPath"/>
    /// altına kendileri yazar.
    /// </summary>
    private readonly string _scratchDirectory =
        System.IO.Path.Combine(System.IO.Path.GetTempPath(), "restaurant-devices-tests", Guid.NewGuid().ToString("N"));

    public override void PreConfigureServices(ServiceConfigurationContext context)
    {
        PreConfigure<AbpSqliteOptions>(x => x.BusyTimeout = null);
    }

    public override void ConfigureServices(ServiceConfigurationContext context)
    {
        context.Services.AddAlwaysAllowAuthorization();
        ConfigureDatabase(context);
        ConfigureDatabaseTransactions(context);
        ConfigureOrganizationUnitDataFilter();
        ConfigureDeviceRuntime();
        ConfigureReleaseStorage();
        ConfigureCertificates(context);
    }

    public const string CertificateZone = "box.test.local";

    /// <summary>
    /// ACME ve Cloudflare yerine sahte otorite. Worker kaydedilmez
    /// (<c>Restaurant.Device.Certificates</c> bağımlanmıyor); testler turu doğrudan sürer.
    /// </summary>
    private void ConfigureCertificates(ServiceConfigurationContext context)
    {
        Configure<Restaurant.Devices.Certificates.BranchBoxCertificateOptions>(options => options.Zone = CertificateZone);

        context.Services.AddSingleton<TestCertificateAuthority>();
        context.Services.Replace(ServiceDescriptor.Singleton<Restaurant.Devices.Certificates.IBranchBoxCertificateIssuer>(
            sp => sp.GetRequiredService<TestCertificateAuthority>()));
        context.Services.Replace(ServiceDescriptor.Singleton<Restaurant.Devices.Certificates.IBranchBoxLanDnsPublisher>(
            sp => sp.GetRequiredService<TestCertificateAuthority>()));
    }

    private void ConfigureReleaseStorage()
    {
        var keys = System.IO.Path.Combine(_scratchDirectory, "update-keys");
        System.IO.Directory.CreateDirectory(keys);

        // Ek klasör boş başlar; geliştirme anahtarı senaryosu testinde içine anahtar yazılır.
        var extraKeys = System.IO.Path.Combine(_scratchDirectory, "extra-keys");
        System.IO.Directory.CreateDirectory(extraKeys);

        Configure<BranchBoxReleaseOptions>(options =>
        {
            options.SigningKeysPath = keys;
            options.ExtraSigningKeysPath = extraKeys;
        });
        Configure<AbpBlobStoringOptions>(options =>
        {
            options.Containers.ConfigureAll((_, container) =>
            {
                container.UseFileSystem(fileSystem => fileSystem.BasePath = System.IO.Path.Combine(_scratchDirectory, "blobs"));
            });
        });
    }

    /// <summary>
    /// Worker'ın kapsamı testte de yapılandırmadan gelir; kutu host'unda bunu
    /// <c>BranchBoxModule</c> yapar.
    ///
    /// <see cref="DeviceCommandWorker"/> BİLEREK kaydedilmez: arka planda dönen bir döngü,
    /// testlerin sıraya aldığı işi onlar bakmadan alır ve doğrulama zamanlamaya bağlı hâle gelir.
    /// Testler <see cref="DeviceCommandProcessor"/>'ı doğrudan sürer; döngünün kendisi zaten
    /// yalnızca bekleme mantığıdır.
    /// </summary>
    private void ConfigureDeviceRuntime()
    {
        Configure<DeviceWorkerOptions>(options =>
        {
            // Testler host kiracısında koşuyor; Guid.Empty gerçek bir kiracı olurdu.
            options.TenantId = null;
            options.OrganizationUnitId = DevicesTestData.WorkerOrganizationUnitId;
            options.BoxId = "test";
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

        try
        {
            if (System.IO.Directory.Exists(_scratchDirectory))
            {
                System.IO.Directory.Delete(_scratchDirectory, recursive: true);
            }
        }
        catch (System.IO.IOException)
        {
            // Geçici klasör; silinemezse bir sonraki koşuyu etkilemez (ad benzersiz).
        }
    }

    private void ConfigureDatabase(ServiceConfigurationContext context)
    {
        _keepAliveConnection = CreateDatabaseAndGetKeepAliveConnection();

        context.Services.AddAbpDbContext<DevicesDbContext>(options =>
        {
            options.AddDefaultRepositories(includeAllEntities: true);
        });

        // BranchBoxAppService şube adını OrganizationUnit'ten okuyor.
        context.Services.AddAbpDbContext<SharedDbContext>(options =>
        {
            options.AddDefaultRepositories(includeAllEntities: true);
        });

        Configure<AbpDbContextOptions>(options =>
        {
            options.PreConfigure<DevicesDbContext>(o => o.DbContextOptions.UseSqlite(_connectionString));
            options.Configure<DevicesDbContext>(o => o.DbContextOptions.UseSqlite(_connectionString));
            options.PreConfigure<SharedDbContext>(o => o.DbContextOptions.UseSqlite(_connectionString));
            options.Configure<SharedDbContext>(o => o.DbContextOptions.UseSqlite(_connectionString));

            // Identity/SettingManagement kendi context'lerini kullanıyor; global fallback onları da
            // aynı veritabanına yönlendirir (Shared.Tests'teki aynı desen).
            options.Configure(o => o.DbContextOptions.UseSqlite(_connectionString));
        });
    }

    private static void ConfigureDatabaseTransactions(ServiceConfigurationContext context)
    {
        context.Services.AddAlwaysDisableUnitOfWorkTransaction();

        // SQLite in-memory'de iç içe transaction desteklenmiyor.
        // Şube kutusu testleri transaction semantiğine bağlı değil.
    }

    /// <summary>
    /// Diğer modül testlerindeki aynı desen: <c>IMultiOrganizationUnit</c> filtresi varsayılan
    /// kapalı; izolasyonu doğrulayan testler kendi içinde açar.
    /// </summary>
    private void ConfigureOrganizationUnitDataFilter()
    {
        Configure<AbpDataFilterOptions>(options =>
        {
            options.DefaultStates[typeof(IMultiOrganizationUnit)] =
                new DataFilterState(isEnabled: false);
        });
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

            new DevicesDbContext(
                new DbContextOptionsBuilder<DevicesDbContext>().UseSqlite(schemaConnection).Options
            ).GetService<IRelationalDatabaseCreator>().CreateTables();

            new SharedDbContext(
                new DbContextOptionsBuilder<SharedDbContext>().UseSqlite(schemaConnection).Options
            ).GetService<IRelationalDatabaseCreator>().CreateTables();
        }

        return keepAlive;
    }
}
