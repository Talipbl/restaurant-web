using Microsoft.AspNetCore.Builder;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Restaurant.Inventory.EntityFrameworkCore;
using Restaurant.Inventory.Services;
using Restaurant.Inventory.Tests.Fakes;
using Restaurant.Products.EntityFrameworkCore;
using Restaurant.Recipes.EntityFrameworkCore;
using Restaurant.Shared.EntityFrameworkCore;
using Restaurant.Shared.Organizations;
using Volo.Abp;
using Volo.Abp.AspNetCore.Mvc;
using Volo.Abp.AspNetCore.TestBase;
using Volo.Abp.BackgroundJobs;
using Volo.Abp.Caching;
using Volo.Abp.Data;
using Volo.Abp.DistributedLocking;
using Volo.Abp.EntityFrameworkCore;
using Volo.Abp.EntityFrameworkCore.Sqlite;
using Volo.Abp.EventBus;
using Volo.Abp.Features;
using Volo.Abp.Modularity;
using Volo.Abp.Uow;

namespace Restaurant.Inventory.Tests;

/// <summary>
/// IngredientAppService.CreateAsync artık tenant'ın tüm OrganizationUnit'ları için stok kaydı
/// açtığından (bkz. Faz B), IRepository&lt;OrganizationUnit, Guid&gt;'e ihtiyaç var. Bu entity
/// Identity modülüne ait ve SharedDbContext (restaurant.shared) tarafından ConfigureIdentity()
/// ile modele dahil ediliyor - Recipe.Tests'teki Product/Inventory DbContext paylaşımıyla aynı
/// desen: SharedDbContext de aynı SQLite bağlantısına eklenip tabloları oluşturuluyor.
/// RecipeEntityFrameworkCoreModule/RecipeDbContext ise IngredientAppService.DeleteAsync'in artık
/// kullandığı IRecipeRepository için gerekli (bkz. REST-77 - malzeme aktif bir reçetede
/// kullanılıyorsa silinemiyor).
/// </summary>
[DependsOn(
    typeof(InventoryApplicationModule),
    typeof(InventoryEntityFrameworkCoreModule),
    typeof(RecipeEntityFrameworkCoreModule),
    typeof(ProductEntityFrameworkCoreModule),
    typeof(SharedEntityFrameworkCoreModule),
    typeof(AbpAspNetCoreTestBaseModule),
    typeof(AbpAspNetCoreMvcModule),
    typeof(AbpEntityFrameworkCoreSqliteModule),
    typeof(AbpEventBusModule),
    typeof(AbpCachingModule),
    typeof(AbpDistributedLockingAbstractionsModule),
    typeof(AbpBackgroundJobsModule)
)]
[AdditionalAssembly(typeof(InventoryApplicationContractsModule))]
public class InventoryTestsModule : AbpModule
{
    private SqliteConnection? _sqliteConnection;

    public override void PreConfigureServices(ServiceConfigurationContext context)
    {
        PreConfigure<AbpSqliteOptions>(x => x.BusyTimeout = null);
    }
    
    public override void ConfigureServices(ServiceConfigurationContext context)
    {
        var configuration = context.Services.GetConfiguration();

        ConfigureAuthorization(context);
        ConfigureDatabase(context);
        ConfigureDatabaseTransactions(context);
        ConfigureOrganizationUnitDataFilter();
        ConfigureFakeOpenOrderCountProvider(context);
        ConfigureFakeStockVisibilityGuard(context);
        ConfigureFakeBusinessDayGuard(context);
        ConfigureFakeFeatureChecker(context);
    }

    /// <summary>
    /// bkz. REST-259/REST-260 - bu test host'unda tam ABP Feature Management modülü yok (bkz.
    /// FakeFeatureChecker sınıf üstü açıklaması); Inventory/Order feature guard'larını testlerden
    /// kontrol edilebilir kılmak için gerçek IFeatureChecker bu sahte ile değiştirilir.
    /// </summary>
    private static void ConfigureFakeFeatureChecker(ServiceConfigurationContext context)
    {
        context.Services.Replace(ServiceDescriptor.Singleton<IFeatureChecker, FakeFeatureChecker>());
    }

    /// <summary>
    /// bkz. REST-215 - InventoryManager artık her stok-etkili adımda IBusinessDayGuard'a bakıyor;
    /// FakeOrderAppService/FakeStockVisibilityGuard ile AYNI gerekçe.
    /// </summary>
    private static void ConfigureFakeBusinessDayGuard(ServiceConfigurationContext context)
    {
        context.Services.Replace(ServiceDescriptor.Singleton<IBusinessDayGuard, FakeBusinessDayGuard>());
    }

    /// <summary>
    /// bkz. REST-211 - AddAlwaysAllowAuthorization() gercek StockVisibilityGuard'in "izinsiz"
    /// dalini bu test host'unda tetiklenemez kildigindan, AppService testleri gizleme senaryosunu
    /// bu sahte uzerinden kurar (bkz. FakeStockVisibilityGuard).
    /// </summary>
    private static void ConfigureFakeStockVisibilityGuard(ServiceConfigurationContext context)
    {
        context.Services.Replace(ServiceDescriptor.Singleton<IStockVisibilityGuard, FakeStockVisibilityGuard>());
    }

    /// <summary>
    /// bkz. REST-208 - StockCountAppService.StartAsync açık adisyon sayısını sorar. bkz. REST-264 -
    /// artık Order'ın IOrderAppService'i DEĞİL, Shared'ın IOpenOrderCountProvider sözleşmesi
    /// üzerinden - gerçek OrderApplicationModule'ü (+ kendi DbContext'ini) bu izole modül testine
    /// eklemek yerine hafif bir test double'ı ile değiştiriyoruz (bkz. FakeOpenOrderCountProvider).
    /// </summary>
    private static void ConfigureFakeOpenOrderCountProvider(ServiceConfigurationContext context)
    {
        context.Services.Replace(ServiceDescriptor.Singleton<IOpenOrderCountProvider, FakeOpenOrderCountProvider>());
    }

    /// <summary>
    /// Product/Recipe modül testlerindekiyle aynı desen: IMultiOrganizationUnit filtresi
    /// varsayılan kapalı, OU izolasyonunu doğrulayan testler kendi içinde
    /// IDataFilter.Enable&lt;IMultiOrganizationUnit&gt;() ile açar.
    /// </summary>
    private void ConfigureOrganizationUnitDataFilter()
    {
        Configure<AbpDataFilterOptions>(options =>
        {
            options.DefaultStates[typeof(IMultiOrganizationUnit)] =
                new DataFilterState(isEnabled: false);
        });
    }

    public override void OnApplicationInitialization(ApplicationInitializationContext context)
    {
        var app = context.GetApplicationBuilder();

        app.UseCorrelationId();
        app.UseAbpRequestLocalization();
        app.UseStaticFiles();
        app.UseRouting();
        app.UseUnitOfWork();
        app.UseConfiguredEndpoints();
    }

    
    public override void OnApplicationShutdown(ApplicationShutdownContext context)
    {
        _sqliteConnection?.Dispose();
    }

    private static void ConfigureAuthorization(ServiceConfigurationContext context)
    {
        /* We don't need to authorization in tests */
        context.Services.AddAlwaysAllowAuthorization();
    }

    private void ConfigureDatabase(ServiceConfigurationContext context)
    {
        _sqliteConnection = CreateDatabaseAndGetConnection();

        context.Services.AddAbpDbContext<InventoryDbContext>(options =>
        {
            options.AddDefaultRepositories(includeAllEntities: true);
        });

        context.Services.AddAbpDbContext<RecipeDbContext>(options =>
        {
            options.AddDefaultRepositories(includeAllEntities: true);
        });

        context.Services.AddAbpDbContext<ProductDbContext>(options =>
        {
            options.AddDefaultRepositories(includeAllEntities: true);
        });

        context.Services.AddAbpDbContext<SharedDbContext>(options =>
        {
            options.AddDefaultRepositories(includeAllEntities: true);
        });

        Configure<AbpDbContextOptions>(options =>
        {
            options.PreConfigure<InventoryDbContext>(opts =>
            {
                opts.DbContextOptions.UseSqlite(_sqliteConnection);
            });

            options.Configure<InventoryDbContext>(opts =>
            {
                opts.DbContextOptions.UseSqlite(_sqliteConnection);
            });

            options.PreConfigure<RecipeDbContext>(opts =>
            {
                opts.DbContextOptions.UseSqlite(_sqliteConnection);
            });

            options.Configure<RecipeDbContext>(opts =>
            {
                opts.DbContextOptions.UseSqlite(_sqliteConnection);
            });

            options.PreConfigure<ProductDbContext>(opts =>
            {
                opts.DbContextOptions.UseSqlite(_sqliteConnection);
            });

            options.Configure<ProductDbContext>(opts =>
            {
                opts.DbContextOptions.UseSqlite(_sqliteConnection);
            });

            options.PreConfigure<SharedDbContext>(opts =>
            {
                opts.DbContextOptions.UseSqlite(_sqliteConnection);
            });

            options.Configure<SharedDbContext>(opts =>
            {
                opts.DbContextOptions.UseSqlite(_sqliteConnection);
            });

            // Identity/SettingManagement modülleri kendi dahili DbContext tiplerini kullanıyor
            // (bu izole modül testinde host'taki [ReplaceDbContext] yok); bu global fallback
            // tip-özel bir override'ı olmayan HERHANGİ bir DbContext'i aynı SQLite bağlantısına
            // yönlendiriyor (Shared.Tests'teki aynı desen).
            options.Configure(opts =>
            {
                opts.DbContextOptions.UseSqlite(_sqliteConnection);
            });
        });
    }

    private void ConfigureDatabaseTransactions(ServiceConfigurationContext context)
    {
        // Artık aynı SQLite bağlantısını paylaşan iki DbContext var (InventoryDbContext +
        // SharedDbContext); Recipe.Tests'teki aynı desen: TransactionBehavior=Disabled TEK
        // BAŞINA yeterli değil çünkü WithUnitOfWorkAsync'in kullandığı `new AbpUnitOfWorkOptions()`
        // IsTransactional'ı zaten true isteyebiliyor - AddAlwaysDisableUnitOfWorkTransaction bunu
        // manuel açılan UOW'lar için de zorunlu olarak kapatıyor (SqliteConnection iç içe
        // transaction desteklemediğinden gerekli).
        context.Services.AddAlwaysDisableUnitOfWorkTransaction();

        Configure<AbpUnitOfWorkDefaultOptions>(options =>
        {
            options.TransactionBehavior = UnitOfWorkTransactionBehavior.Disabled;
        });
    }


    private static SqliteConnection CreateDatabaseAndGetConnection()
    {
        var connection = new SqliteConnection("Data Source=:memory:");
        connection.Open();

        // RecipeDbContext'in RecipeItems tablosu IngredientDefinitions'a FK kuruyor (bkz.
        // RecipeDbContextModelCreatingExtensions); Recipe.Tests'teki aynı desen - iki ayrı
        // DbContext'in aynı bağlantıda sırayla tablo oluşturmasıyla ilgili FK doğrulama
        // sorunlarını önlemek için kapatılıyor.
        var pragmaCommand = connection.CreateCommand();
        pragmaCommand.CommandText = "PRAGMA foreign_keys = OFF;";
        pragmaCommand.ExecuteNonQuery();

        var inventoryOptions = new DbContextOptionsBuilder<InventoryDbContext>()
            .UseSqlite(connection)
            .Options;

        using (var context = new InventoryDbContext(inventoryOptions))
        {
            context.GetService<IRelationalDatabaseCreator>().CreateTables();
        }

        var recipeOptions = new DbContextOptionsBuilder<RecipeDbContext>()
            .UseSqlite(connection)
            .Options;

        using (var context = new RecipeDbContext(recipeOptions))
        {
            context.GetService<IRelationalDatabaseCreator>().CreateTables();
        }

        var productOptions = new DbContextOptionsBuilder<ProductDbContext>()
            .UseSqlite(connection)
            .Options;

        using (var context = new ProductDbContext(productOptions))
        {
            context.GetService<IRelationalDatabaseCreator>().CreateTables();
        }

        var sharedOptions = new DbContextOptionsBuilder<SharedDbContext>()
            .UseSqlite(connection)
            .Options;

        using (var context = new SharedDbContext(sharedOptions))
        {
            context.GetService<IRelationalDatabaseCreator>().CreateTables();
        }

        return connection;
    }
}
