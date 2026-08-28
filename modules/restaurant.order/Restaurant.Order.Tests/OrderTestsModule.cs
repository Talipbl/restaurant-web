using Microsoft.AspNetCore.Builder;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Restaurant.Inventory;
using Restaurant.Inventory.EntityFrameworkCore;
using Restaurant.Order.EntityFrameworkCore;
using Restaurant.Order.Tests.Fakes;
using Restaurant.Products.EntityFrameworkCore;
using Restaurant.Recipes.EntityFrameworkCore;
using Restaurant.Shared.EntityFrameworkCore;
using Restaurant.Shared.Organizations;
using Volo.Abp;
using Volo.Abp.AspNetCore.Mvc;
using Volo.Abp.AspNetCore.TestBase;
using Volo.Abp.Caching;
using Volo.Abp.Data;
using Volo.Abp.DistributedLocking;
using Volo.Abp.EntityFrameworkCore;
using Volo.Abp.EntityFrameworkCore.Sqlite;
using Volo.Abp.EventBus;
using Volo.Abp.Features;
using Volo.Abp.Modularity;
using Volo.Abp.Uow;

namespace Restaurant.Order.Tests;

/// <summary>
/// OrderManager, OrganizationUnit.Code'dan şube kodu okumak için IRepository&lt;OrganizationUnit, Guid&gt;'e
/// ihtiyaç duyuyor - bu yüzden Inventory.Tests'teki aynı desen: SharedDbContext (ConfigureIdentity()
/// içerir) de aynı SQLite bağlantısına eklenip tabloları oluşturuluyor.
/// Inventory.Application/EntityFrameworkCore + Recipe.EntityFrameworkCore, OrderLineFiredEto/
/// OrderLineVoidedEto'nun GERÇEK handler'ları (OrderLineFiredEventHandler/OrderLineVoidedEventHandler)
/// üzerinden uçtan uca (Order → event → Inventory) doğrulanabilmesi için eklendi (bkz.
/// OrderAppService_EventPublishing_Tests - REST-103/131 hata durumunda geri alma testi).
/// </summary>
[DependsOn(
    typeof(OrderApplicationModule),
    typeof(OrderEntityFrameworkCoreModule),
    typeof(ProductEntityFrameworkCoreModule),
    typeof(SharedEntityFrameworkCoreModule),
    typeof(InventoryApplicationModule),
    typeof(InventoryEntityFrameworkCoreModule),
    typeof(RecipeEntityFrameworkCoreModule),
    typeof(AbpAspNetCoreTestBaseModule),
    typeof(AbpAspNetCoreMvcModule),
    typeof(AbpEntityFrameworkCoreSqliteModule),
    typeof(AbpEventBusModule),
    typeof(AbpCachingModule),
    typeof(AbpDistributedLockingAbstractionsModule)
)]
public class OrderTestsModule : AbpModule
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
        ConfigureFakeBusinessDayGuard(context);
        ConfigureFakeCashSessionGuard(context);
        ConfigureFakeFeatureChecker(context);
    }

    /// <summary>bkz. Restaurant.Inventory.Tests.InventoryTestsModule.ConfigureFakeFeatureChecker İLE AYNI gerekçe.</summary>
    private static void ConfigureFakeFeatureChecker(ServiceConfigurationContext context)
    {
        context.Services.Replace(ServiceDescriptor.Singleton<IFeatureChecker, FakeFeatureChecker>());
    }

    /// <summary>
    /// bkz. REST-215 - OrderManager artık her satış-etkili adımda IBusinessDayGuard'a bakıyor; bu
    /// paketteki testler iş günü akışını değil sipariş davranışını doğruladığından varsayılan
    /// olarak açık kabul eden test double'ı kullanılır (bkz. FakeBusinessDayGuard).
    /// </summary>
    private static void ConfigureFakeBusinessDayGuard(ServiceConfigurationContext context)
    {
        context.Services.Replace(ServiceDescriptor.Singleton<IBusinessDayGuard, FakeBusinessDayGuard>());
    }

    /// <summary>
    /// bkz. REST-216/217 - OrderAppService.AddPaymentAsync artık nakit ödemede ICashSessionGuard'a
    /// bakıyor; AYNI gerekçeyle varsayılan olarak açık oturumlu kabul eden test double'ı kullanılır.
    /// </summary>
    private static void ConfigureFakeCashSessionGuard(ServiceConfigurationContext context)
    {
        context.Services.Replace(ServiceDescriptor.Singleton<ICashSessionGuard, FakeCashSessionGuard>());
    }

    /// <summary>
    /// Diğer modül testlerindeki aynı desen: IMultiOrganizationUnit filtresi varsayılan kapalı;
    /// bu izolasyonu doğrulayan testler kendi içinde IDataFilter.Enable&lt;IMultiOrganizationUnit&gt;()
    /// ile açar.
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

        context.Services.AddAbpDbContext<OrderDbContext>(options =>
        {
            options.AddDefaultRepositories(includeAllEntities: true);
        });

        context.Services.AddAbpDbContext<SharedDbContext>(options =>
        {
            options.AddDefaultRepositories(includeAllEntities: true);
        });

        context.Services.AddAbpDbContext<ProductDbContext>(options =>
        {
            options.AddDefaultRepositories(includeAllEntities: true);
        });

        context.Services.AddAbpDbContext<InventoryDbContext>(options =>
        {
            options.AddDefaultRepositories(includeAllEntities: true);
        });

        context.Services.AddAbpDbContext<RecipeDbContext>(options =>
        {
            options.AddDefaultRepositories(includeAllEntities: true);
        });

        Configure<AbpDbContextOptions>(options =>
        {
            options.PreConfigure<OrderDbContext>(opts =>
            {
                opts.DbContextOptions.UseSqlite(_sqliteConnection);
            });

            options.Configure<OrderDbContext>(opts =>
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

            options.PreConfigure<ProductDbContext>(opts =>
            {
                opts.DbContextOptions.UseSqlite(_sqliteConnection);
            });

            options.Configure<ProductDbContext>(opts =>
            {
                opts.DbContextOptions.UseSqlite(_sqliteConnection);
            });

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

            // Identity/SettingManagement modülleri kendi dahili DbContext tiplerini kullanıyor
            // (bu izole modül testinde host'taki [ReplaceDbContext] yok); bu global fallback
            // tip-özel bir override'ı olmayan HERHANGİ bir DbContext'i aynı SQLite bağlantısına
            // yönlendiriyor (Inventory.Tests/Shared.Tests'teki aynı desen).
            options.Configure(opts =>
            {
                opts.DbContextOptions.UseSqlite(_sqliteConnection);
            });
        });
    }

    private void ConfigureDatabaseTransactions(ServiceConfigurationContext context)
    {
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

        var pragmaCommand = connection.CreateCommand();
        pragmaCommand.CommandText = "PRAGMA foreign_keys = OFF;";
        pragmaCommand.ExecuteNonQuery();

        var orderOptions = new DbContextOptionsBuilder<OrderDbContext>()
            .UseSqlite(connection)
            .Options;

        using (var context = new OrderDbContext(orderOptions))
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

        var productOptions = new DbContextOptionsBuilder<ProductDbContext>()
            .UseSqlite(connection)
            .Options;

        using (var context = new ProductDbContext(productOptions))
        {
            context.GetService<IRelationalDatabaseCreator>().CreateTables();
        }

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

        return connection;
    }
}
