using Microsoft.AspNetCore.Builder;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Restaurant.Order.Services;
using Restaurant.Products.Services;
using Restaurant.Shared.EntityFrameworkCore;
using Restaurant.Shared.MultiTenancy;
using Restaurant.Shared.Organizations;
using Restaurant.Shared.Tests.Fakes;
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

namespace Restaurant.Shared.Tests;

[DependsOn(
    typeof(SharedApplicationModule),
    typeof(SharedEntityFrameworkCoreModule),
    typeof(AbpAspNetCoreTestBaseModule),
    typeof(AbpAspNetCoreMvcModule),
    typeof(AbpEntityFrameworkCoreSqliteModule),
    typeof(AbpEventBusModule),
    typeof(AbpCachingModule),
    typeof(AbpDistributedLockingAbstractionsModule)
)]
[AdditionalAssembly(typeof(SharedApplicationContractsModule))]
public class SharedTestsModule : AbpModule
{
    /// <summary>
    /// Adlandırılmış, "shared cache" modunda bir SQLite in-memory veritabanı. Aynı TEK
    /// SqliteConnection NESNESİNİ (object) tüm DbContext'lere zorlamak yerine (ki bu, farklı DI
    /// scope'larından - ör. OrganizationUnitScopeProvider'ın IServiceScopeFactory.CreateScope() ile
    /// açtığı yeni scope'lardan - gelen DbContext'lerin AYNI fiziksel bağlantı nesnesi üzerinde
    /// eşzamanlı transaction açmaya çalışmasına ve "SqliteConnection does not support nested
    /// transactions" hatasına yol açıyordu), her DbContext KENDİ SqliteConnection nesnesini açar;
    /// Mode=Memory;Cache=Shared sayesinde hepsi AYNI mantıksal veriye bakar. Süreç boyunca EN AZ bir
    /// bağlantının açık kalması gerekiyor (yoksa shared-cache DB yok olur) - bunu _keepAliveConnection sağlıyor.
    /// </summary>
    private const string ConnectionString = "Data Source=RestaurantSharedTestsDb;Mode=Memory;Cache=Shared";

    private SqliteConnection? _keepAliveConnection;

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
        ConfigureFakeOrderAppService(context);
        ConfigureFakeOrderReportAppService(context);
        ConfigureFakeDepartmentAppService(context);
        ConfigureFakeProductCategoryAppService(context);
        ConfigureFakeProductVariantsAppService(context);
        ConfigureFakeTenantDomainDnsVerifier(context);
        ConfigureFakeFeatureChecker(context);
    }

    /// <summary>bkz. Restaurant.Inventory.Tests.InventoryTestsModule.ConfigureFakeFeatureChecker İLE AYNI gerekçe.</summary>
    private static void ConfigureFakeFeatureChecker(ServiceConfigurationContext context)
    {
        context.Services.Replace(ServiceDescriptor.Singleton<IFeatureChecker, FakeFeatureChecker>());
    }

    /// <summary>bkz. REST-242 - testlerde gerçek DNS sorgusu yapılmasın diye. Singleton: testler DI'dan çözüp ResultFactory'yi konfigüre edebilsin.</summary>
    private static void ConfigureFakeTenantDomainDnsVerifier(ServiceConfigurationContext context)
    {
        context.Services.Replace(ServiceDescriptor.Singleton<ITenantDomainDnsVerifier, FakeTenantDomainDnsVerifier>());
    }

    /// <summary>
    /// bkz. REST-215/216/220 - CashSessionAppService IOrderAppService'e bağımlı, ama bu test modülü
    /// gerçek Order modülünü (Inventory.Tests İLE AYNI desen, REST-208) yüklemiyor - yalnızca
    /// OrderApplicationContractsModule (arayüzler) yüklü, gerçek OrderAppService DEĞİL. Bu kayıt
    /// olmadan CashSessionAppService DI'dan hiç ÇÖZÜLEMEZ.
    /// bkz. REST-264 - BusinessDayAppService artık IOrderAppService yerine IOpenOrderCountProvider
    /// enjekte ediyor; FakeOrderAppService İKİ arayüzü de karşıladığından (bkz. sınıf üstü açıklaması)
    /// AYNI singleton örneğe yönlendirilir - iki ayrı sahte örnek olursa BusinessDayAppService_Tests'in
    /// SetOpenOrderCount setter'ı, tüketicinin gördüğü örnekten sessizce ayrışırdı.
    /// </summary>
    private static void ConfigureFakeOrderAppService(ServiceConfigurationContext context)
    {
        context.Services.Replace(ServiceDescriptor.Singleton<IOrderAppService, FakeOrderAppService>());
        context.Services.Replace(ServiceDescriptor.Singleton(sp => (IOpenOrderCountProvider)sp.GetRequiredService<IOrderAppService>()));
    }

    /// <summary>bkz. ConfigureFakeOrderAppService İLE AYNI gerekçe - REST-215 sonrası refactor'da IOrderAppService'ten ayrışan IOrderReportAppService için.
    /// bkz. REST-263 - FakeOrderReportAppService İKİ arayüzü de karşıladığından (bkz. sınıf üstü açıklaması), IOrderReportQueryService
    /// AYNI singleton örneğe (fabrika ile IOrderReportAppService kaydından okunarak) yönlendirilir - iki ayrı sahte örnek OLURSA
    /// testlerin Set*Async setter'ları (IOrderReportAppService üzerinden çağrılan) tüketicilerin gördüğü (IOrderReportQueryService
    /// üzerinden) örnekten SESSİZCE ayrışırdı.</summary>
    private static void ConfigureFakeOrderReportAppService(ServiceConfigurationContext context)
    {
        context.Services.Replace(ServiceDescriptor.Singleton<IOrderReportAppService, FakeOrderReportAppService>());
        context.Services.Replace(ServiceDescriptor.Singleton(sp => (IOrderReportQueryService)sp.GetRequiredService<IOrderReportAppService>()));
    }

    /// <summary>
    /// bkz. REST-219 - ConfigureFakeOrderAppService İLE AYNI gerekçe: DayEndReportGenerator
    /// IDepartmentAppService'e bağımlı, ama gerçek Product modülü bu test host'unda yüklü değil.
    /// </summary>
    private static void ConfigureFakeDepartmentAppService(ServiceConfigurationContext context)
    {
        context.Services.Replace(ServiceDescriptor.Singleton<IDepartmentAppService, FakeDepartmentAppService>());
    }

    /// <summary>bkz. REST-222 - ConfigureFakeDepartmentAppService İLE AYNI gerekçe: SalesReportAppService IProductCategoryAppService'e bağımlı.</summary>
    private static void ConfigureFakeProductCategoryAppService(ServiceConfigurationContext context)
    {
        context.Services.Replace(ServiceDescriptor.Singleton<IProductCategoryAppService, FakeProductCategoryAppService>());
    }

    /// <summary>bkz. REST-222 - ConfigureFakeDepartmentAppService İLE AYNI gerekçe: SalesReportAppService (kombo bileşen dağılımı) IProductVariantsAppService'e bağımlı.</summary>
    private static void ConfigureFakeProductVariantsAppService(ServiceConfigurationContext context)
    {
        context.Services.Replace(ServiceDescriptor.Singleton<IProductVariantsAppService, FakeProductVariantsAppService>());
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
        _keepAliveConnection?.Dispose();
    }

    private static void ConfigureAuthorization(ServiceConfigurationContext context)
    {
        /* We don't need to authorization in tests */
        context.Services.AddAlwaysAllowAuthorization();
    }

    private void ConfigureDatabase(ServiceConfigurationContext context)
    {
        _keepAliveConnection = CreateDatabaseAndGetKeepAliveConnection();

        context.Services.AddAbpDbContext<SharedDbContext>(options =>
        {
            options.AddDefaultRepositories(includeAllEntities: true);
        });

        Configure<AbpDbContextOptions>(options =>
        {
            options.PreConfigure<SharedDbContext>(opts =>
            {
                opts.DbContextOptions.UseSqlite(ConnectionString);
            });

            options.Configure<SharedDbContext>(opts =>
            {
                opts.DbContextOptions.UseSqlite(ConnectionString);
            });

            // Identity/SettingManagement modülleri kendi dahili DbContext tiplerini kullanıyor
            // (host'ta [ReplaceDbContext] ile SharedDbContext'e yönlendirilmiyorlar). Bu global
            // fallback, tip-özel bir override'ı olmayan HERHANGİ bir DbContext'i (Identity'nin
            // kendi context'i dahil) aynı shared-cache SQLite veritabanına yönlendiriyor -
            // production'da WebModule.cs'in SqlServer için yaptığı global Configure(...) ile aynı fikir.
            options.Configure(opts =>
            {
                opts.DbContextOptions.UseSqlite(ConnectionString);
            });
        });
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

    /// <summary>
    /// Recipe.Tests'teki aynı desen: bu test projesi SharedDbContext'in yanı sıra ABP Identity/
    /// SettingManagement modüllerinin KENDİ dahili DbContext tiplerini de (aynı fiziksel SQLite
    /// bağlantısına yönlendirilmiş ama AYRI ChangeTracker'lara sahip) kullanıyor. TransactionBehavior
    /// Auto iken, tek bir WithUnitOfWorkAsync bloğu içinde birden fazla DbContext'in SaveChanges'i
    /// SQLite üzerinde iç içe transaction/concurrency hatalarına yol açabiliyor (SqliteConnection
    /// nested transaction desteklemiyor). Disabled, her DbContext'in kendi SaveChanges'ini bağımsız
    /// commit etmesini sağlayarak bu SQLite'a özgü sınırlamayı ortadan kaldırıyor.
    /// </summary>
    private void ConfigureDatabaseTransactions(ServiceConfigurationContext context)
    {
        Configure<AbpUnitOfWorkDefaultOptions>(options =>
        {
            options.TransactionBehavior = UnitOfWorkTransactionBehavior.Disabled;
        });
    }

    private static SqliteConnection CreateDatabaseAndGetKeepAliveConnection()
    {
        var connection = new SqliteConnection(ConnectionString);
        connection.Open();

        var options = new DbContextOptionsBuilder<SharedDbContext>()
            .UseSqlite(connection)
            .Options;

        using (var context = new SharedDbContext(options))
        {
            context.GetService<IRelationalDatabaseCreator>().CreateTables();
        }

        return connection;
    }
}
