using Microsoft.AspNetCore.Builder;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Restaurant.Inventory.EntityFrameworkCore;
using Restaurant.Products.EntityFrameworkCore;
using Restaurant.Products.Tests.Fakes;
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
using Volo.Abp.SettingManagement.EntityFrameworkCore;
using Volo.Abp.Uow;

namespace Restaurant.Products.Tests;

/// <summary>
/// RecipeEntityFrameworkCoreModule/RecipeDbContext, ProductsAppService.DeleteAsync'in artık
/// kullandığı IRecipeRepository için gerekli (bkz. REST-77 - reçetesi olan aktif bir ürün
/// silinemiyor). SharedEntityFrameworkCoreModule/SharedDbContext (ConfigureIdentity() içerir) -
/// bkz. REST-183b - ModifierGroupsAppService artık şube adı görüntülemek için
/// IRepository&lt;OrganizationUnit, Guid&gt;'e ihtiyaç duyuyor (Order.Tests'teki AYNI desen).
/// </summary>
[DependsOn(
    typeof(ProductApplicationModule),
    typeof(ProductEntityFrameworkCoreModule),
    typeof(RecipeEntityFrameworkCoreModule),
    typeof(InventoryEntityFrameworkCoreModule),
    typeof(SharedEntityFrameworkCoreModule),
    typeof(AbpAspNetCoreTestBaseModule),
    typeof(AbpEntityFrameworkCoreSqliteModule),
    typeof(AbpEventBusModule),
    typeof(AbpCachingModule),
    typeof(AbpDistributedLockingAbstractionsModule)
)]
[AdditionalAssembly(typeof(ProductApplicationContractsModule))]
public class ProductTestsModule : AbpModule
{
    private SqliteConnection? _sqliteConnection;
    private SqliteConnection? _settingManagementSqliteConnection;
    private QueryCountInterceptor? _queryCountInterceptor;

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
        ConfigureFakeFeatureChecker(context);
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
        _settingManagementSqliteConnection?.Dispose();
    }

    private static void ConfigureAuthorization(ServiceConfigurationContext context)
    {
        /* We don't need to authorization in tests */
        context.Services.AddAlwaysAllowAuthorization();
    }

    /// <summary>bkz. Restaurant.Shared.Tests.SharedTestsModule.ConfigureFakeFeatureChecker İLE AYNI gerekçe (bkz. REST-265 - FakeFeatureChecker sınıf üstü açıklaması).</summary>
    private static void ConfigureFakeFeatureChecker(ServiceConfigurationContext context)
    {
        context.Services.Replace(ServiceDescriptor.Singleton<IFeatureChecker, FakeFeatureChecker>());
    }

    private void ConfigureDatabase(ServiceConfigurationContext context)
    {
        _sqliteConnection = CreateDatabaseAndGetConnection();
        _settingManagementSqliteConnection = CreateSettingManagementDatabaseAndGetConnection();
        _queryCountInterceptor = new QueryCountInterceptor();
        context.Services.AddSingleton(_queryCountInterceptor);

        context.Services.AddAbpDbContext<ProductDbContext>(options =>
        {
            options.AddDefaultRepositories(includeAllEntities: true);
        });

        context.Services.AddAbpDbContext<RecipeDbContext>(options =>
        {
            options.AddDefaultRepositories(includeAllEntities: true);
        });

        context.Services.AddAbpDbContext<InventoryDbContext>(options =>
        {
            options.AddDefaultRepositories(includeAllEntities: true);
        });

        context.Services.AddAbpDbContext<SharedDbContext>(options =>
        {
            options.AddDefaultRepositories(includeAllEntities: true);
        });

        context.Services.AddAbpDbContext<SettingManagementDbContext>(options => { });

        // Override SQL Server configuration from ProductEntityFrameworkCoreModule
        Configure<AbpDbContextOptions>(options =>
        {
            options.PreConfigure<ProductDbContext>(opts =>
            {
                opts.DbContextOptions.UseSqlite(_sqliteConnection, sqliteOpts =>
                    sqliteOpts.UseQuerySplittingBehavior(QuerySplittingBehavior.SplitQuery));
            });

            options.Configure<ProductDbContext>(opts =>
            {
                opts.DbContextOptions.UseSqlite(_sqliteConnection, sqliteOpts =>
                    sqliteOpts.UseQuerySplittingBehavior(QuerySplittingBehavior.SplitQuery));
                opts.DbContextOptions.AddInterceptors(_queryCountInterceptor);
            });

            options.PreConfigure<RecipeDbContext>(opts =>
            {
                opts.DbContextOptions.UseSqlite(_sqliteConnection);
            });

            options.Configure<RecipeDbContext>(opts =>
            {
                opts.DbContextOptions.UseSqlite(_sqliteConnection);
                opts.DbContextOptions.AddInterceptors(_queryCountInterceptor);
            });

            options.PreConfigure<InventoryDbContext>(opts =>
            {
                opts.DbContextOptions.UseSqlite(_sqliteConnection);
            });

            options.Configure<InventoryDbContext>(opts =>
            {
                opts.DbContextOptions.UseSqlite(_sqliteConnection);
                opts.DbContextOptions.AddInterceptors(_queryCountInterceptor);
            });

            options.PreConfigure<SharedDbContext>(opts =>
            {
                opts.DbContextOptions.UseSqlite(_sqliteConnection);
            });

            options.Configure<SharedDbContext>(opts =>
            {
                opts.DbContextOptions.UseSqlite(_sqliteConnection);
                opts.DbContextOptions.AddInterceptors(_queryCountInterceptor);
            });

            // bkz. REST-183b - Identity/diğer alt modüller kendi dahili DbContext tiplerini
            // kullanıyor (bu izole modül testinde host'taki [ReplaceDbContext] yok); bu global
            // fallback tip-özel bir override'ı olmayan HERHANGİ bir DbContext'i (ör. IdentityDbContext)
            // aynı SQLite bağlantısına yönlendiriyor (Order.Tests'teki AYNI desen).
            options.Configure(opts =>
            {
                opts.DbContextOptions.UseSqlite(_sqliteConnection);
            });

            // Restaurant.Shared.EntityFrameworkCore -> AbpSettingManagementEntityFrameworkCoreModule
            // bağımlılığı üzerinden ISettingProvider, DB tabanlı Tenant/Global setting value
            // provider'ları da devreye sokuyor; bu izole modül testinde de bir bağlantı ve şema
            // olmazsa "No configuration found for SettingManagementDbContext" hatası alınır.
            options.PreConfigure<SettingManagementDbContext>(opts =>
            {
                opts.DbContextOptions.UseSqlite(_settingManagementSqliteConnection);
            });

            options.Configure<SettingManagementDbContext>(opts =>
            {
                opts.DbContextOptions.UseSqlite(_settingManagementSqliteConnection);
            });
        });
    }

    /// <summary>
    /// Production'da (WebModule.cs) bu filtre varsayılan olarak açık, çünkü orada middleware
    /// her istekte CurrentOu/AccessibleOrganizationUnitIds'i preload ediyor. Modül testlerinde
    /// böyle bir middleware yok ve çoğu test (ör. ProductRepository_Tests) OU ile hiç
    /// ilgilenmiyor; bu yüzden burada varsayılan KAPALI tutuluyor, OU izolasyonunu doğrulayan
    /// testler filtreyi kendi içinde IDataFilter.Enable&lt;IMultiOrganizationUnit&gt;() ile açıyor.
    /// </summary>
    private void ConfigureOrganizationUnitDataFilter()
    {
        Configure<AbpDataFilterOptions>(options =>
        {
            options.DefaultStates[typeof(IMultiOrganizationUnit)] =
                new DataFilterState(isEnabled: false);
        });
    }

    private void ConfigureDatabaseTransactions(ServiceConfigurationContext context)
    {
        // Keep transactions enabled for tests
        Configure<AbpUnitOfWorkDefaultOptions>(options =>
        {
            options.TransactionBehavior = UnitOfWorkTransactionBehavior.Auto;
        });
    }


    private static SqliteConnection CreateDatabaseAndGetConnection()
    {
        var connection = new SqliteConnection("Data Source=:memory:");
        connection.Open();

        // RecipeDbContext'in RecipeItems tablosu IngredientDefinitions'a FK kuruyor, ancak bu
        // izole modül testinde InventoryDbContext yok - Recipe.Tests'teki aynı desen (bkz.
        // RecipeTestsModule) uyarınca cross-context FK doğrulaması testler için kapatılıyor.
        var pragmaCommand = connection.CreateCommand();
        pragmaCommand.CommandText = "PRAGMA foreign_keys = OFF;";
        pragmaCommand.ExecuteNonQuery();

        var options = new DbContextOptionsBuilder<ProductDbContext>()
            .UseSqlite(connection)
            .Options;

        using (var context = new ProductDbContext(options))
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

        // bkz. REST-200: ProductsAppService artık IRepository<IngredientDefinition, Guid>
        // kullanıyor (StockIngredientDefinitionId doğrulaması için) - IngredientDefinitions
        // tablosunun gerçekten var olması gerekiyor (eskiden yalnızca FK tanımı için yeterliydi).
        var inventoryOptions = new DbContextOptionsBuilder<InventoryDbContext>()
            .UseSqlite(connection)
            .Options;

        using (var context = new InventoryDbContext(inventoryOptions))
        {
            context.GetService<IRelationalDatabaseCreator>().CreateTables();
        }

        // bkz. REST-183b - SharedDbContext.OnModelCreating ConfigureIdentity() çağırır; Identity
        // tablolarının (OrganizationUnit dahil) bu bağlantıda gerçekten var olması gerekiyor.
        var sharedOptions = new DbContextOptionsBuilder<SharedDbContext>()
            .UseSqlite(connection)
            .Options;

        using (var context = new SharedDbContext(sharedOptions))
        {
            context.GetService<IRelationalDatabaseCreator>().CreateTables();
        }

        return connection;
    }

    private static SqliteConnection CreateSettingManagementDatabaseAndGetConnection()
    {
        var connection = new SqliteConnection("Data Source=:memory:");
        connection.Open();

        var options = new DbContextOptionsBuilder<SettingManagementDbContext>()
            .UseSqlite(connection)
            .Options;

        using (var context = new SettingManagementDbContext(options))
        {
            context.GetService<IRelationalDatabaseCreator>().CreateTables();
        }

        return connection;
    }
}
