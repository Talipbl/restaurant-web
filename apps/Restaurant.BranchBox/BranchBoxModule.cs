using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Logging;
using Restaurant.Inventory;
using Restaurant.Inventory.EntityFrameworkCore;
using Restaurant.Order;
using Restaurant.Order.EntityFrameworkCore;
using Restaurant.Products;
using Restaurant.Products.EntityFrameworkCore;
using Restaurant.Recipes;
using Restaurant.Recipes.EntityFrameworkCore;
using Restaurant.Devices;
using Restaurant.Devices.Adapters.Simulation;
using Restaurant.Devices.Runtime;
using Restaurant.Sync;
using Restaurant.Sync.Runtime;
using Restaurant.Sync.Outbox;
using Restaurant.Shared;
using Restaurant.Shared.Data;
using Restaurant.Shared.EntityFrameworkCore;
using Restaurant.Shared.Organizations;
using Restaurant.BranchBox.Middlewares;
using Restaurant.BranchBox.Cloud;
using Restaurant.BranchBox.Clock;
using Restaurant.Shared.Middlewares;
using Restaurant.Devices.Identity;
using Restaurant.Persistence.Data;
using Volo.Abp.AspNetCore.Mvc;
using Volo.Abp.AuditLogging.EntityFrameworkCore;
using Volo.Abp.Autofac;
using Volo.Abp.AutoMapper;
using Volo.Abp.BackgroundJobs.EntityFrameworkCore;
using Volo.Abp.BlobStoring.Database.EntityFrameworkCore;
using Volo.Abp.Caching;
using Volo.Abp.Data;
using Volo.Abp.EntityFrameworkCore;
using Volo.Abp.EntityFrameworkCore.SqlServer;
using Volo.Abp.FeatureManagement.EntityFrameworkCore;
using Volo.Abp.Identity.AspNetCore;
using Volo.Abp.Identity.EntityFrameworkCore;
using Volo.Abp;
using Volo.Abp.Modularity;
using Volo.Abp.OpenIddict.EntityFrameworkCore;
using Volo.Abp.PermissionManagement.EntityFrameworkCore;
using Volo.Abp.PermissionManagement.Identity;
using Volo.Abp.SettingManagement.EntityFrameworkCore;
using Volo.Abp.Swashbuckle;
using Volo.Abp.TenantManagement.EntityFrameworkCore;

namespace Restaurant.BranchBox;

/// <summary>
/// Şube kutusunun ABP modülü. Bulut host'u (<c>WebModule</c>) ile AYNI iş modüllerini
/// referanslar — ayrı bir "hafif POS motoru" değildir; sipariş invariant'ları, KDV, kampanya
/// dağıtımı ve stok tüketimi tek kod tabanında kalır (bkz. ADR.md → ŞUBE KUTUSU).
///
/// Buluttan farkları BİLİNÇLİDİR ve şunlardır:
/// <list type="bullet">
/// <item>Razor Pages, LeptonX teması ve Account/TenantManagement/Identity YÖNETİM ekranları yok —
/// kutu yalnızca API ve SPA servis eder.</item>
/// <item>OpenIddict SUNUCUSU yok; kutu token dağıtmaz, çerez oturumu kullanır.</item>
/// <item>Tenant resolver zinciri yok; kiracı ve şube yapılandırmadan sabitlenir
/// (bkz. <see cref="SiteScopeMiddleware"/>).</item>
/// <item>Onboarding zorlaması yok; kutu provizyonlanmış bir şubeye kurulur.</item>
/// <item>API yüzeyi beyaz listeyle sınırlıdır (bkz. <see cref="ApiAllowListMiddleware"/>).</item>
/// </list>
/// </summary>
[DependsOn(
    // ABP çerçeve paketleri — UI/tema/Account paketleri BİLEREK yok.
    typeof(AbpAspNetCoreMvcModule),
    typeof(AbpAutofacModule),
    typeof(AbpAutoMapperModule),
    typeof(AbpCachingModule),
    typeof(AbpSwashbuckleModule),

    // Çerez tabanlı kimlik doğrulama. Account.Web/OpenIddict SUNUCUSU yok - kutu token dağıtmaz.
    typeof(AbpIdentityAspNetCoreModule),
    typeof(AbpPermissionManagementDomainIdentityModule),

    // WebDbContext bu modüllerin şemasını da yapılandırdığı için EF modülleri gerekir.
    typeof(AbpAuditLoggingEntityFrameworkCoreModule),
    typeof(AbpFeatureManagementEntityFrameworkCoreModule),
    typeof(AbpIdentityEntityFrameworkCoreModule),
    typeof(AbpOpenIddictEntityFrameworkCoreModule),
    typeof(AbpTenantManagementEntityFrameworkCoreModule),
    typeof(AbpPermissionManagementEntityFrameworkCoreModule),
    typeof(AbpSettingManagementEntityFrameworkCoreModule),
    typeof(AbpBackgroundJobsEntityFrameworkCoreModule),
    typeof(BlobStoringDatabaseEntityFrameworkCoreModule),
    typeof(AbpEntityFrameworkCoreSqlServerModule)
)]
[DependsOn(
    // WebDbContext ve migration seti bu modülde (bkz. PersistenceModule).
    typeof(PersistenceModule),
    typeof(RecipeEntityFrameworkCoreModule),
    typeof(RecipeHttpApiModule),
    typeof(RecipeApplicationModule),
    typeof(InventoryEntityFrameworkCoreModule),
    typeof(InventoryHttpApiModule),
    typeof(InventoryApplicationModule),
    typeof(ProductEntityFrameworkCoreModule),
    typeof(ProductHttpApiModule),
    typeof(ProductApplicationModule),
    typeof(OrderEntityFrameworkCoreModule),
    typeof(OrderHttpApiModule),
    typeof(OrderApplicationModule),
    typeof(SharedEntityFrameworkCoreModule),
    typeof(SharedBranchBoxHttpApiModule),
    // bkz. REST-297 - PIN kurulumu ve oturum kilidi zorlamaları; bulut host'uyla AYNI sınıflar.
    typeof(SharedAspNetCoreModule),
    typeof(SharedApplicationModule),
    typeof(DevicesApplicationModule),
    typeof(DevicesBranchBoxModule),
    // bkz. REST-296 - katalog senkronunun kutu tarafı.
    typeof(SyncBranchBoxModule)
)]
public class BranchBoxModule : AbpModule
{
    /// <summary>
    /// bkz. REST-297 - host'un KENDİ controller'ları (yerel giriş) da map'lensin diye.
    ///
    /// Bir modül assembly'si kendiliğinden MVC uygulama parçası olmaz: controller yazmak tek
    /// başına uç nokta üretmez, yol 404 döner ve sebep hiçbir yerde görünmez — beyaz listenin
    /// verdiği 404'ten de ayırt edilemez. Modül projeleri bunu kendi
    /// <c>PreConfigureServices</c>'lerinde yapıyor (bkz. <c>SharedBranchBoxHttpApiModule</c>);
    /// host'un da yapması gerekiyor.
    /// </summary>
    public override void PreConfigureServices(ServiceConfigurationContext context)
    {
        PreConfigure<IMvcBuilder>(builder =>
        {
            builder.AddApplicationPartIfNotExists(typeof(BranchBoxModule).Assembly);
        });
    }

    public override void ConfigureServices(ServiceConfigurationContext context)
    {
        var configuration = context.Services.GetConfiguration();

        var options = new BranchBoxOptions();
        configuration.GetSection(BranchBoxOptions.SectionName).Bind(options);
        // Yanlış yapılandırılmış bir kutunun sessizce "kiracısız" başlaması, yanlış şubeye satış
        // yazmaktan daha iyi değildir; açılışta patlaması tercih edilir.
        options.Validate();
        context.Services.Configure<BranchBoxOptions>(
            configuration.GetSection(BranchBoxOptions.SectionName));

        var cloudOptions = new BranchBoxCloudAgentOptions();
        configuration.GetSection(BranchBoxCloudAgentOptions.SectionName).Bind(cloudOptions);
        cloudOptions.Validate();
        context.Services.Configure<BranchBoxCloudAgentOptions>(
            configuration.GetSection(BranchBoxCloudAgentOptions.SectionName));

        var clockOptions = new BranchBoxClockOptions();
        configuration.GetSection(BranchBoxClockOptions.SectionName).Bind(clockOptions);
        clockOptions.Validate();
        context.Services.Configure<BranchBoxClockOptions>(
            configuration.GetSection(BranchBoxClockOptions.SectionName));

        var paths = new BranchBoxPaths(Microsoft.Extensions.Options.Options.Create(cloudOptions));
        Directory.CreateDirectory(paths.DataProtectionKeysPath);
        var dataProtection = context.Services
            .AddDataProtection()
            .PersistKeysToFileSystem(new DirectoryInfo(paths.DataProtectionKeysPath))
            .SetApplicationName("Restaurant.BranchBox");
        if (OperatingSystem.IsWindows())
        {
            dataProtection.ProtectKeysWithDpapi(protectToLocalMachine: true);
        }

        context.Services.AddSingleton(paths);
        context.Services.Replace(
            ServiceDescriptor.Singleton<IBranchBoxIdentityStore, FileBranchBoxIdentityStore>());
        context.Services.Replace(
            ServiceDescriptor.Transient<IBusinessDayOpeningPolicy, BranchBoxBusinessDayOpeningPolicy>());
        context.Services.TryAddSingleton(TimeProvider.System);
        context.Services.Replace(ServiceDescriptor.Singleton<IBranchBoxClock, Clock.BranchBoxClock>());
        context.Services.AddSingleton<BranchBoxRuntimeInfo>();
        context.Services.AddTransient<IBranchBoxHeartbeatCollector, BranchBoxHeartbeatCollector>();
        context.Services.AddTransient<IBranchBoxCloudClient, BranchBoxCloudClient>();
        context.Services.AddTransient<BranchBoxCloudAgent>();
        context.Services.AddHttpClient(BranchBoxCloudClient.HttpClientName);
        context.Services.AddHostedService<BranchBoxCloudWorker>();

        ConfigureDatabase(context);
        ConfigureLocalAuthentication(context);
        ConfigureDeviceRuntime(context, options);
        ConfigureCatalogSync(context, options, cloudOptions);
        ConfigureCommandSync(context, options, cloudOptions);

        // bkz. REST-307 - sertifika sağlayıcısı. Program.cs onu Kestrel'e bağlarken zaten
        // kaydeder; TryAdd, o örneğin KORUNMASINI sağlar (aynı dosyayı iki ayrı önbellekle okuyan
        // iki örnek istemiyoruz). Test host'u Program.cs'i çalıştırmadığı için kayıt burada da
        // gerekli — aksi hâlde health check bağımlılığını çözemez ve /health topluca düşer.
        context.Services.TryAddSingleton(serviceProvider => new Security.BranchBoxCertificateProvider(
            options,
            serviceProvider.GetRequiredService<ILogger<Security.BranchBoxCertificateProvider>>()));

        // Sertifika durumu health'te görünür; sessizce eskiyen sertifika bir sabah şubenin
        // hiçbir terminalinin bağlanamaması demektir.
        context.Services
            .AddHealthChecks()
            .AddCheck<Security.BranchBoxCertificateHealthCheck>("branchbox-lan-certificate")
            // bkz. REST-297 - "bağlantısızken son bilinen durum yönetici ekranında görünür"
            // kriterinin kutu tarafındaki karşılığı; /health, kutu buluta ulaşamazken de cevap
            // veren tek noktadır.
            .AddCheck<Security.BranchBoxIdentityFreshnessHealthCheck>("branchbox-identity-freshness")
            .AddCheck<Clock.BranchBoxClockHealthCheck>("branchbox-clock");

        context.Services.AddAbpSwaggerGen(swaggerOptions =>
        {
            swaggerOptions.CustomSchemaIds(type => type.FullName);
        });
    }

    /// <summary>
    /// bkz. REST-310 - cihaz komut döngüsünün kurulumu.
    ///
    /// Worker'ın kiracı/şubesi <see cref="BranchBoxOptions"/>'tan gelir: worker HTTP isteğinin
    /// dışında koşar ve <see cref="SiteScopeMiddleware"/>'in kurduğu kapsam onu kapsamaz.
    ///
    /// Döngü YALNIZCA burada, yani kutu host'unda başlatılır. Modülün kendisi hosted service
    /// kaydetseydi, modülü referanslayan her test host'u da farkında olmadan bir arka plan
    /// döngüsü başlatırdı ve testler birbirinin kuyruğundan iş çalardı.
    /// </summary>
    private void ConfigureDeviceRuntime(ServiceConfigurationContext context, BranchBoxOptions boxOptions)
    {
        var configuration = context.Services.GetConfiguration();

        context.Services.Configure<SimulatedDeviceOptions>(
            configuration.GetSection(SimulatedDeviceOptions.SectionName));

        context.Services.Configure<DeviceWorkerOptions>(workerOptions =>
        {
            configuration.GetSection(DeviceWorkerOptions.SectionName).Bind(workerOptions);

            // Kutunun kimliği tek bir yerde tanımlıdır; worker ayarında ikinci kez yazılmasına
            // izin vermek, iki değerin ayrışıp worker'ın YANLIŞ ŞUBENİN kuyruğunu boşaltmasına
            // kapı açardı.
            workerOptions.TenantId = boxOptions.TenantId;
            workerOptions.OrganizationUnitId = boxOptions.OrganizationUnitId;
            workerOptions.BoxId = boxOptions.BoxId ?? boxOptions.OrganizationUnitId.ToString("N");
        });

        context.Services.AddHostedService<DeviceCommandWorker>();
    }

    /// <summary>
    /// bkz. REST-296 - katalog senkronunun kurulumu.
    ///
    /// Kutunun kiracı/şubesi <see cref="BranchBoxOptions"/>'tan gelir; senkron ayarında ikinci
    /// kez yazılmasına izin vermek, iki değerin ayrışıp kutunun YANLIŞ ŞUBENİN kataloğunu
    /// çekmesine kapı açardı. Kutu kimliği (BoxId) ise senkron ayarında da bulunabilir çünkü
    /// provizyon sonrası oraya yazılır.
    /// </summary>
    private void ConfigureCatalogSync(
        ServiceConfigurationContext context,
        BranchBoxOptions boxOptions,
        BranchBoxCloudAgentOptions cloudOptions)
    {
        var configuration = context.Services.GetConfiguration();

        context.Services.Configure<CatalogSyncOptions>(syncOptions =>
        {
            configuration.GetSection(CatalogSyncOptions.SectionName).Bind(syncOptions);

            syncOptions.TenantId = boxOptions.TenantId;
            syncOptions.OrganizationUnitId = boxOptions.OrganizationUnitId;
            syncOptions.CloudBaseUrl = cloudOptions.Enabled ? cloudOptions.CloudBaseUrl : null;
        });

        context.Services.AddHttpClient(HttpCatalogSyncClient.HttpClientName);
        context.Services.AddHostedService<CatalogSyncWorker>();

        // bkz. REST-297 - kimlik kanalı. Kiracı/şube yine tek kaynaktan; bulut adresi de katalogla
        // aynı ajan ayarından gelir ki iki kanal farklı buluta bakmasın.
        context.Services.Configure<IdentitySyncOptions>(identityOptions =>
        {
            configuration.GetSection(IdentitySyncOptions.SectionName).Bind(identityOptions);

            identityOptions.TenantId = boxOptions.TenantId;
            identityOptions.OrganizationUnitId = boxOptions.OrganizationUnitId;
            identityOptions.CloudBaseUrl = cloudOptions.Enabled ? cloudOptions.CloudBaseUrl : null;
        });

        context.Services.AddHttpClient(HttpIdentitySyncClient.HttpClientName);
        context.Services.AddHostedService<IdentitySyncWorker>();
    }

    /// <summary>
    /// REST-298 komut outbox göndericisi. Replay endpoint'i REST-299'da açılacağı için özellik
    /// yapılandırmada varsayılan kapalıdır; outbox kaydı çevrimdışıyken her durumda devam eder.
    /// </summary>
    private void ConfigureCommandSync(
        ServiceConfigurationContext context,
        BranchBoxOptions boxOptions,
        BranchBoxCloudAgentOptions cloudOptions)
    {
        var configuration = context.Services.GetConfiguration();

        context.Services.Configure<SyncCommandOptions>(syncOptions =>
        {
            configuration.GetSection(SyncCommandOptions.SectionName).Bind(syncOptions);
            syncOptions.TenantId = boxOptions.TenantId;
            syncOptions.OrganizationUnitId = boxOptions.OrganizationUnitId;
            syncOptions.CloudBaseUrl = cloudOptions.Enabled ? cloudOptions.CloudBaseUrl : null;
        });

        context.Services.AddHttpClient(HttpSyncCommandClient.HttpClientName);
        context.Services.AddHostedService<SyncCommandWorker>();
    }

    /// <summary>
    /// bkz. REST-297 - kutunun kendi çerez oturumu.
    ///
    /// <para>
    /// <b>Çerez adı kutuya özel.</b> Bulut ve kutu aynı tarayıcıda aynı ada sahip iki çerez
    /// verseydi, biri diğerini ezerdi: kasiyer kutuda çalışırken bulut sekmesini açmak yerel
    /// oturumu düşürürdü. Şifreleme zaten ayrı (kutunun Data Protection anahtarları
    /// <c>identity/keys</c> altında, bkz. REST-317), yani çerezler karşılıklı olarak
    /// çözülemiyor — ad ayrımı bunun görünür tarafı.
    /// </para>
    ///
    /// <para>
    /// Yetkisiz istek 302 DEĞİL 401 döner. Kutuda yönlendirilecek bir giriş sayfası yok
    /// (Account modülü ve tema bilerek alınmadı); React istemci 401'i görüp kendi giriş
    /// ekranını gösterir. Yönlendirme bırakılsaydı istemci HTML bir sayfayı JSON sanıp
    /// ayrıştırma hatası verirdi.
    /// </para>
    /// </summary>
    private void ConfigureLocalAuthentication(ServiceConfigurationContext context)
    {
        context.Services.ConfigureApplicationCookie(options =>
        {
            options.Cookie.Name = ".Restaurant.BranchBox.Identity";
            options.Cookie.HttpOnly = true;
            options.Cookie.SameSite = SameSiteMode.Lax;

            // Şube LAN'ı HTTPS ile sunuluyor (bkz. REST-307); sertifika henüz inmemişken de
            // giriş denenebilsin diye SameAsRequest.
            options.Cookie.SecurePolicy = CookieSecurePolicy.SameAsRequest;

            options.Events.OnRedirectToLogin = ctx =>
            {
                ctx.Response.StatusCode = StatusCodes.Status401Unauthorized;
                return Task.CompletedTask;
            };

            options.Events.OnRedirectToAccessDenied = ctx =>
            {
                ctx.Response.StatusCode = StatusCodes.Status403Forbidden;
                return Task.CompletedTask;
            };
        });
    }

    private void ConfigureDatabase(ServiceConfigurationContext context)
    {
        var configuration = context.Services.GetConfiguration();

        // Bulut host'uyla AYNI DbContext ve AYNI migration seti (Restaurant.Persistence);
        // ikinci bir şema kaynağı yok.
        context.Services.AddAbpDbContext<WebDbContext>(options =>
        {
            options.AddDefaultRepositories(includeAllEntities: true);
        });

        // Sağlayıcı seçimi yapılandırmadan okunur ve VARSAYILAN SQL Server'dır. Bu dikişin sebebi
        // somut: test host'u gerçek BranchBoxModule'ü yüklüyor ve modülün sağlayıcı seçimini
        // dışarıdan geçersiz kılmak güvenilir değil - bir kez bu yüzden smoke testi geliştirme
        // veritabanına yazdı. Testler bu bayrağı kapatıp kendi bellek içi SQLite'ını verir.
        var useSqlServer = configuration.GetValue($"{BranchBoxOptions.SectionName}:UseSqlServer", true);

        if (useSqlServer)
        {
            Configure<AbpDbContextOptions>(options =>
            {
                options.Configure(configurationContext =>
                {
                    configurationContext.UseSqlServer();
                });
            });
        }

        Configure<AbpDataFilterOptions>(options =>
        {
            options.DefaultStates[typeof(IMultiOrganizationUnit)] =
                new DataFilterState(isEnabled: true);
        });
    }

    public override void OnApplicationInitialization(ApplicationInitializationContext context)
    {
        var app = context.GetApplicationBuilder();
        var env = context.GetEnvironment();

        // Beyaz liste EN BAŞTA: kapsam dışı bir uç nokta hiç eşleşmeye çalışılmadan 404 olur ve
        // veritabanına dokunan hiçbir ara katmandan geçmez. Sonraya konursa, veritabanı erişilemez
        // olduğunda kapalı olması gereken uç nokta 404 yerine 500 döner - yani "yok" cevabı bile
        // veritabanına bağımlı hâle gelir.
        app.UseMiddleware<ApiAllowListMiddleware>();

        // Sağlık da veritabanının ÖNÜNDE: kutu, veritabanı veya bulut erişilemezken de sorulduğunda
        // CEVAP VEREBİLMELİDİR. Sağlık ucunun kendisinin patlaması, izlemenin kör kalması demektir
        // (bkz. ADR.md → "İnternet yok" ile "kutuya ulaşılamıyor" ayrımı: ikisi farklı prosedür
        // tetikler, ayırt edebilmek için kutunun cevap vermesi gerekir).
        app.UseHealthChecks("/health");

        if (env.IsDevelopment())
        {
            app.UseDeveloperExceptionPage();
        }

        app.UseAbpRequestLocalization();
        app.UseCorrelationId();

        app.UseStaticFiles();
        app.UseRouting();
        app.UseAbpSecurityHeaders();
        app.UseAuthentication();

        // Kiracı ve şube sabitleme UoW'den ÖNCE - aksi hâlde UoW boş kiracıyla açılır.
        app.UseMiddleware<SiteScopeMiddleware>();

        app.UseUnitOfWork();
        app.UseMiddleware<TerminalClockMiddleware>();
        app.UseDynamicClaims();
        app.UseAuthorization();

        // bkz. REST-297 - oturum güvenliği zorlamaları. Sıra bulut hattındakiyle aynı: kilit
        // kontrolü PIN kurulumundan ÖNCE. Tersi olsaydı PIN'i silinmiş kilitli bir kullanıcı,
        // kilidi hiç görmeden 428 alır ve kilidi açacağı ekrana ulaşamazdı.
        //
        // İkisi de /api/abp/application-configuration'ı DIŞARIDA bırakır ve bu istisna
        // pazarlık konusu değildir: FED-160'ta bootstrap ucu zorlamalara takıldığında canlıda
        // sonsuz login döngüsü oluştu (bkz. ADR.md → auth bootstrap uç noktası).
        // bkz. REST-297 - iptal ve çevrimdışı ömür kontrolü DİĞER İKİSİNDEN ÖNCE: iptal edilmiş
        // bir kullanıcıya "PIN kur" ya da "kilidi aç" demek anlamsız, o oturum zaten geçersiz.
        app.UseMiddleware<BranchBoxSessionPolicyMiddleware>();
        app.UseMiddleware<SessionLockEnforcementMiddleware>();
        app.UseMiddleware<RequirePinSetupMiddleware>();

        if (env.IsDevelopment())
        {
            app.UseSwagger();
            app.UseAbpSwaggerUI(swaggerOptions =>
            {
                swaggerOptions.SwaggerEndpoint("/swagger/v1/swagger.json", "Site Controller API");
            });
        }

        app.UseAuditing();
        app.UseConfiguredEndpoints(endpoints =>
        {
            endpoints.MapFallbackToFile("/app", "app/index.html");
            endpoints.MapFallbackToFile("/app/{*path}", "app/index.html");
        });
    }
}
