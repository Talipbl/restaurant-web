using Microsoft.AspNetCore.Builder;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.DependencyInjection;
using Restaurant.Products.EntityFrameworkCore;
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
using Volo.Abp.Modularity;
using Volo.Abp.Uow;

namespace Restaurant.Products.Tests;

[DependsOn(
    typeof(ProductApplicationModule),
    typeof(ProductEntityFrameworkCoreModule),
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

        context.Services.AddAbpDbContext<ProductDbContext>(options =>
        {
            options.AddDefaultRepositories(includeAllEntities: true);
        });

        // Override SQL Server configuration from ProductEntityFrameworkCoreModule
        Configure<AbpDbContextOptions>(options =>
        {
            options.PreConfigure<ProductDbContext>(opts =>
            {
                opts.DbContextOptions.UseSqlite(_sqliteConnection);
            });

            options.Configure<ProductDbContext>(opts =>
            {
                opts.DbContextOptions.UseSqlite(_sqliteConnection);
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

        var options = new DbContextOptionsBuilder<ProductDbContext>()
            .UseSqlite(connection)
            .Options;

        using (var context = new ProductDbContext(options))
        {
            context.GetService<IRelationalDatabaseCreator>().CreateTables();
        }

        return connection;
    }
}
