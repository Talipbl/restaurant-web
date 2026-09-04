using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Restaurant.Inventory.EntityFrameworkCore;
using Restaurant.Order.EntityFrameworkCore;
using Restaurant.Products.EntityFrameworkCore;
using Restaurant.Recipes.EntityFrameworkCore;
using Restaurant.Shared.EntityFrameworkCore;
using Restaurant.Sync.EntityFrameworkCore;
using Restaurant.Shared.Organizations;
using Restaurant.BranchBox.Tests.Fakes;
using Restaurant.Persistence.Data;
using Volo.Abp;
using Volo.Abp.AspNetCore.TestBase;
using Volo.Abp.Data;
using Volo.Abp.EntityFrameworkCore;
using Volo.Abp.EntityFrameworkCore.Sqlite;
using Volo.Abp.Features;
using Volo.Abp.Modularity;
using Volo.Abp.Uow;

namespace Restaurant.BranchBox.Tests;

/// <summary>
/// Smoke testinin host'u. GERÇEK <see cref="BranchBoxModule"/>'ü yükler — testin değeri
/// zaten burada: kutunun modül kompozisyonunun ayakta olup olmadığını, bulut host'unu hiç
/// çalıştırmadan doğrular.
///
/// Değiştirilen tek şey veritabanı sağlayıcısıdır (SQL Server → bellek içi SQLite). Kutunun
/// kendi middleware'leri, tenant/şube sabitlemesi ve API beyaz listesi AYNEN çalışır.
/// </summary>
[DependsOn(
    typeof(BranchBoxModule),
    typeof(AbpAspNetCoreTestBaseModule),
    typeof(AbpEntityFrameworkCoreSqliteModule)
)]
public class BranchBoxTestsModule : AbpModule
{
    private SqliteConnection? _sqliteConnection;

    public override void PreConfigureServices(ServiceConfigurationContext context)
    {
        PreConfigure<AbpSqliteOptions>(x => x.BusyTimeout = null);
    }

    public override void ConfigureServices(ServiceConfigurationContext context)
    {
        context.Services.AddAlwaysAllowAuthorization();

        // Kutunun kendi ConfigureServices'i zaten AddAbpDbContext<WebDbContext> yaptı; burada
        // yalnızca sağlayıcı SQLite'a çevriliyor. Sonradan çalışan Configure kazanır.
        _sqliteConnection = CreateDatabaseAndGetConnection();

        Configure<AbpDbContextOptions>(options =>
        {
            options.PreConfigure<WebDbContext>(opts => opts.DbContextOptions.UseSqlite(_sqliteConnection!));
            options.Configure<WebDbContext>(opts => opts.DbContextOptions.UseSqlite(_sqliteConnection!));

            // Modül EF modülleri KENDİ context tipleri için SQL Server'ı tip-özel olarak
            // ayarlıyor (ör. ProductEntityFrameworkCoreModule → Configure<ProductDbContext>).
            // Tip-özel ayar global ayarı yener, bu yüzden global SQLite fallback'i tek başına
            // yetmiyor; her biri ayrıca geçersiz kılınmalı.
            options.Configure<OrderDbContext>(opts => opts.DbContextOptions.UseSqlite(_sqliteConnection!));
            options.Configure<ProductDbContext>(opts => opts.DbContextOptions.UseSqlite(_sqliteConnection!));
            options.Configure<InventoryDbContext>(opts => opts.DbContextOptions.UseSqlite(_sqliteConnection!));
            options.Configure<RecipeDbContext>(opts => opts.DbContextOptions.UseSqlite(_sqliteConnection!));
            options.Configure<SharedDbContext>(opts => opts.DbContextOptions.UseSqlite(_sqliteConnection!));
            // bkz. REST-296 - katalog sürümü sağlayıcısı CatalogSyncState'i SyncDbContext
            // üzerinden okuyor; [ReplaceDbContext] yalnızca ISyncDbContext ARAYÜZÜNÜ WebDbContext'e
            // yönlendirir, somut tipi değil. Bu satır olmadan kutu smoke testi sipariş açarken
            // gerçek SQL Server'a bağlanmayı deniyor.
            options.Configure<SyncDbContext>(opts => opts.DbContextOptions.UseSqlite(_sqliteConnection!));

            options.Configure(opts => opts.DbContextOptions.UseSqlite(_sqliteConnection!));
        });

        context.Services.AddAlwaysDisableUnitOfWorkTransaction();
        Configure<AbpUnitOfWorkDefaultOptions>(options =>
        {
            options.TransactionBehavior = UnitOfWorkTransactionBehavior.Disabled;
        });

        context.Services.Replace(ServiceDescriptor.Singleton<IBusinessDayGuard, AlwaysOpenBusinessDayGuard>());
        context.Services.Replace(ServiceDescriptor.Singleton<ICashSessionGuard, AlwaysOpenCashSessionGuard>());
        context.Services.Replace(ServiceDescriptor.Singleton<IFeatureChecker, PermissiveFeatureChecker>());
    }

    public override void OnApplicationShutdown(ApplicationShutdownContext context)
    {
        _sqliteConnection?.Dispose();
    }

    private static SqliteConnection CreateDatabaseAndGetConnection()
    {
        var connection = new SqliteConnection("Data Source=:memory:");
        connection.Open();

        var pragmaCommand = connection.CreateCommand();
        pragmaCommand.CommandText = "PRAGMA foreign_keys = OFF;";
        pragmaCommand.ExecuteNonQuery();

        // Kutu tek DbContext kullanıyor (WebDbContext tüm modül arayüzlerini üstleniyor), bu yüzden
        // modül testlerinin aksine burada context başına ayrı tablo oluşturma gerekmiyor.
        var options = new DbContextOptionsBuilder<WebDbContext>()
            .UseSqlite(connection)
            .Options;

        using (var dbContext = new WebDbContext(options))
        {
            dbContext.GetService<IRelationalDatabaseCreator>().CreateTables();
        }

        return connection;
    }
}
