using Microsoft.AspNetCore.Builder;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Restaurant.Inventory.EntityFrameworkCore;
using Restaurant.Products.EntityFrameworkCore;
using Restaurant.Recipes.EntityFrameworkCore;
using Restaurant.Recipes.Tests.Fakes;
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

namespace Restaurant.Recipes.Tests;

/// <summary>
/// RecipeAppService, Product ve Ingredient repository'lerine cross-module bağımlı olduğu için
/// ProductEntityFrameworkCoreModule'e (ve onun transitif bağımlılığı olan
/// InventoryEntityFrameworkCoreModule'e) DependsOn eklendi - böylece bu modüllerin
/// gerçek AppService/repository davranışları izole modül testinde çalıştırılabiliyor.
/// SharedEntityFrameworkCoreModule ise RecipeAppService'in artık kullandığı
/// IRepository&lt;OrganizationUnit, Guid&gt; için gerekli (bkz. Faz C, Inventory.Tests'teki aynı desen).
/// </summary>
[DependsOn(
    typeof(RecipeApplicationModule),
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
[AdditionalAssembly(typeof(RecipeApplicationModule))]
public class RecipeTestsModule : AbpModule
{
    private SqliteConnection? _sqliteConnection;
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
        ConfigureFakeFeatureChecker(context);
    }

    /// <summary>bkz. Restaurant.Inventory.Tests.InventoryTestsModule.ConfigureFakeFeatureChecker İLE AYNI gerekçe.</summary>
    private static void ConfigureFakeFeatureChecker(ServiceConfigurationContext context)
    {
        context.Services.Replace(ServiceDescriptor.Singleton<IFeatureChecker, FakeFeatureChecker>());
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
        _queryCountInterceptor = new QueryCountInterceptor();
        context.Services.AddSingleton(_queryCountInterceptor);

        context.Services.AddAbpDbContext<RecipeDbContext>(options =>
        {
            options.AddDefaultRepositories();
        });

        // RecipeAppService, Product ve Ingredient repository'lerini kullanıyor; bu yüzden
        // Product/Inventory DbContext'leri de AYNI paylaşılan SQLite bağlantısına bağlanıyor
        // (WebDbContext'in production'da tek bir bağlantı üzerinde tüm modülleri birleştirmesiyle aynı fikir).
        context.Services.AddAbpDbContext<ProductDbContext>(options =>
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

        Configure<AbpDbContextOptions>(options =>
        {
            options.Configure<RecipeDbContext>(opts =>
            {
                opts.UseSqlite(_sqliteConnection);
                opts.DbContextOptions.AddInterceptors(_queryCountInterceptor);
            });

            options.Configure<ProductDbContext>(opts =>
            {
                opts.DbContextOptions.UseSqlite(_sqliteConnection);
                opts.DbContextOptions.AddInterceptors(_queryCountInterceptor);
            });

            options.Configure<InventoryDbContext>(opts =>
            {
                opts.DbContextOptions.UseSqlite(_sqliteConnection);
                opts.DbContextOptions.AddInterceptors(_queryCountInterceptor);
            });

            options.Configure<SharedDbContext>(opts =>
            {
                opts.DbContextOptions.UseSqlite(_sqliteConnection);
                opts.DbContextOptions.AddInterceptors(_queryCountInterceptor);
            });

            // Identity/SettingManagement modüllerinin kendi dahili DbContext'leri için global
            // fallback (Shared.Tests'teki aynı desen).
            options.Configure(opts =>
            {
                opts.DbContextOptions.UseSqlite(_sqliteConnection);
            });
        });

        // Product/Ingredient IMultiOrganizationUnit implement ediyor; Recipe testleri OU
        // seçmediğinden filtre varsayılan kapalı tutuluyor (Product modülündeki aynı desen).
        Configure<AbpDataFilterOptions>(options =>
        {
            options.DefaultStates[typeof(IMultiOrganizationUnit)] =
                new DataFilterState(isEnabled: false);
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

        // Disable foreign key constraints for testing
        var command = connection.CreateCommand();
        command.CommandText = "PRAGMA foreign_keys = OFF;";
        command.ExecuteNonQuery();

        new RecipeDbContext(
            new DbContextOptionsBuilder<RecipeDbContext>().UseSqlite(connection).Options
        ).GetService<IRelationalDatabaseCreator>().CreateTables();

        new ProductDbContext(
            new DbContextOptionsBuilder<ProductDbContext>().UseSqlite(connection).Options
        ).GetService<IRelationalDatabaseCreator>().CreateTables();

        new InventoryDbContext(
            new DbContextOptionsBuilder<InventoryDbContext>().UseSqlite(connection).Options
        ).GetService<IRelationalDatabaseCreator>().CreateTables();

        new SharedDbContext(
            new DbContextOptionsBuilder<SharedDbContext>().UseSqlite(connection).Options
        ).GetService<IRelationalDatabaseCreator>().CreateTables();

        return connection;
    }
}
