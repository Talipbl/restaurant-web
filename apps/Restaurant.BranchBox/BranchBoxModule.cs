using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Restaurant.BranchBox.Clock;
using Restaurant.BranchBox.Cloud;
using Restaurant.BranchBox.Cloud.Rollout;
using Restaurant.BranchBox.Middlewares;
using Restaurant.Devices;
using Restaurant.Devices.Adapters.Simulation;
using Restaurant.Devices.Identity;
using Restaurant.Devices.Runtime;
using Restaurant.Inventory;
using Restaurant.Inventory.EntityFrameworkCore;
using Restaurant.Order;
using Restaurant.Order.EntityFrameworkCore;
using Restaurant.Persistence.Data;
using Restaurant.Products;
using Restaurant.Products.EntityFrameworkCore;
using Restaurant.Recipes;
using Restaurant.Recipes.EntityFrameworkCore;
using Restaurant.Shared;
using Restaurant.Shared.EntityFrameworkCore;
using Restaurant.Shared.Middlewares;
using Restaurant.Shared.Organizations;
using Restaurant.Sync;
using Restaurant.Sync.Bootstrap;
using Restaurant.Sync.BranchCommands;
using Restaurant.Sync.Outbox;
using Restaurant.Sync.Runtime;
using Volo.Abp;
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
using Volo.Abp.Modularity;
using Volo.Abp.OpenIddict.EntityFrameworkCore;
using Volo.Abp.PermissionManagement.EntityFrameworkCore;
using Volo.Abp.PermissionManagement.Identity;
using Volo.Abp.SettingManagement.EntityFrameworkCore;
using Volo.Abp.Swashbuckle;
using Volo.Abp.TenantManagement.EntityFrameworkCore;

namespace Restaurant.BranchBox;

/// <summary>
/// Şube kutusunun ABP modülü. Bulut host'u (<c>WebModule</c>) ile aynı iş modüllerini referanslar.
/// <para>
/// <list type="bullet">
/// <item>Kutu yalnızca API ve SPA servis eder.</item>
/// <item>OpenIddict sunucusu yok; kutu token dağıtmaz, çerez oturumu kullanır.</item>
/// <item>Tenant resolver zinciri yok; kiracı ve şube yapılandırmadan sabitlenir (bkz. <see cref="BranchBoxScopeMiddleware"/>).</item>
/// <item>Onboarding zorlaması yok; kutu provizyonlanmış bir şubeye kurulur.</item>
/// <item>API yüzeyi beyaz listeyle sınırlıdır (bkz. <see cref="ApiAllowListMiddleware"/>).</item>
/// </list>
/// </para>
/// </summary>
[DependsOn(
    typeof(AbpAspNetCoreMvcModule),
    typeof(AbpAutofacModule),
    typeof(AbpAutoMapperModule),
    typeof(AbpCachingModule),
    typeof(AbpSwashbuckleModule),

    typeof(AbpIdentityAspNetCoreModule),
    typeof(AbpPermissionManagementDomainIdentityModule),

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
    typeof(PersistenceModule),
    typeof(RecipeEntityFrameworkCoreModule),
    typeof(RecipeBranchBoxHttpApiModule),
    typeof(RecipeApplicationModule),
    typeof(InventoryEntityFrameworkCoreModule),
    typeof(InventoryBranchBoxHttpApiModule),
    typeof(InventoryApplicationModule),
    typeof(ProductEntityFrameworkCoreModule),
    typeof(ProductBranchBoxHttpApiModule),
    typeof(ProductApplicationModule),
    typeof(OrderEntityFrameworkCoreModule),
    typeof(OrderBranchBoxHttpApiModule),
    typeof(OrderApplicationModule),
    typeof(SharedEntityFrameworkCoreModule),
    typeof(SharedBranchBoxHttpApiModule),
    typeof(SharedAspNetCoreModule),
    typeof(SharedApplicationModule),
    typeof(DevicesApplicationModule),
    typeof(DevicesBranchBoxModule),
    typeof(SyncBranchBoxModule)
)]
public class BranchBoxModule : AbpModule
{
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
        options.Validate();
        context.Services.Configure<BranchBoxOptions>(
            configuration.GetSection(BranchBoxOptions.SectionName));

        var cloudOptions = new BranchBoxCloudAgentOptions();
        configuration.GetSection(BranchBoxCloudAgentOptions.SectionName).Bind(cloudOptions);
        cloudOptions.Validate();
        context.Services.Configure<BranchBoxCloudAgentOptions>(
            configuration.GetSection(BranchBoxCloudAgentOptions.SectionName));

        // Yazılım hedefi çekme ayarları.
        var rolloutOptions = new BranchBoxRolloutOptions();
        configuration.GetSection(BranchBoxRolloutOptions.SectionName).Bind(rolloutOptions);
        rolloutOptions.Validate();
        context.Services.Configure<BranchBoxRolloutOptions>(
            configuration.GetSection(BranchBoxRolloutOptions.SectionName));

        // Yönetilen LAN sertifikası döngüsü.
        var certificateOptions = new Security.Certificates.BranchBoxLanCertificateOptions();
        configuration.GetSection(Security.Certificates.BranchBoxLanCertificateOptions.SectionName).Bind(certificateOptions);
        certificateOptions.Validate();
        context.Services.Configure<Security.Certificates.BranchBoxLanCertificateOptions>(
            configuration.GetSection(Security.Certificates.BranchBoxLanCertificateOptions.SectionName));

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
        context.Services.Replace(ServiceDescriptor.Singleton<IBranchBoxClock, BranchBoxClock>());
        context.Services.AddSingleton<BranchBoxRuntimeInfo>();
        context.Services.Replace(
            ServiceDescriptor.Singleton<IBranchBoxSoftwareVersionProvider, BranchBoxSoftwareVersionProvider>());
        context.Services.AddTransient<IBranchBoxHeartbeatCollector, BranchBoxHeartbeatCollector>();

        // heartbeat kanal katkıcıları; kayıt sırası rapor sırasıdır. Açık kayıt
        // bilinçli: [ExposeServices] yazılmamış bir IBranchBoxHeartbeatChannelContributor ABP'nin
        // convention'ına uymaz ve IEnumerable sessizce boş gelirdi (bkz. CLAUDE.md).
        context.Services.AddTransient<IBranchBoxHeartbeatChannelContributor, CatalogChannelContributor>();
        context.Services.AddTransient<IBranchBoxHeartbeatChannelContributor, IdentityChannelContributor>();
        context.Services.AddTransient<IBranchBoxHeartbeatChannelContributor, ConfigurationChannelContributor>();
        context.Services.AddTransient<IBranchBoxHeartbeatChannelContributor, DefinitionsChannelContributor>();
        context.Services.AddTransient<IBranchBoxHeartbeatChannelContributor, StockCommandsChannelContributor>();
        context.Services.AddTransient<IBranchBoxHeartbeatChannelContributor, SoftwareRolloutChannelContributor>();
        context.Services.AddTransient<IBranchBoxHeartbeatChannelContributor, Security.Certificates.CertificateRotationChannelContributor>();
        context.Services.AddTransient<IBranchBoxHeartbeatChannelContributor, BootstrapRecoveryChannelContributor>();
        context.Services.AddTransient<IBranchBoxCloudClient, BranchBoxCloudClient>();
        context.Services.AddTransient<BranchBoxCloudAgent>();
        context.Services.AddHttpClient(BranchBoxCloudClient.HttpClientName);
        context.Services.AddHostedService<BranchBoxCloudWorker>();

        // Yazılım hedefini çeken ayrı döngü (heartbeat'i bekletmez).
        context.Services.AddSingleton<IBranchBoxRolloutStateStore, FileBranchBoxRolloutStateStore>();
        context.Services.AddTransient<IBranchBoxRolloutClient, BranchBoxRolloutClient>();
        context.Services.AddTransient<BranchBoxRolloutService>();
        context.Services.AddHostedService<BranchBoxRolloutWorker>();

        ConfigureDatabase(context);
        ConfigureLocalAuthentication(context);
        ConfigureDeviceRuntime(context, options);
        ConfigureCatalogSync(context, options, cloudOptions);
        ConfigureCommandSync(context, options, cloudOptions);
        ConfigureBranchCommands(context, options, cloudOptions);

        // Kutu anahtarını kendisi üretir, bulut ACME ile sertifikayı alır.
        // Program.cs aynı örnekleri Kestrel için önceden kaydeder; buradaki TryAdd test host'ları içindir.
        context.Services.TryAddSingleton(serviceProvider => new Security.Certificates.BranchBoxLanCertificateStore(
            Security.Certificates.BranchBoxLanCertificateStore.PathFor(serviceProvider.GetRequiredService<BranchBoxPaths>()),
            serviceProvider.GetRequiredService<ILogger<Security.Certificates.BranchBoxLanCertificateStore>>()));
        context.Services.TryAddSingleton(serviceProvider => new Security.BranchBoxCertificateProvider(
            options,
            serviceProvider.GetRequiredService<ILogger<Security.BranchBoxCertificateProvider>>(),
            serviceProvider.GetRequiredService<Security.Certificates.BranchBoxLanCertificateStore>()));
        context.Services.AddTransient<Security.Certificates.IBranchBoxLanCertificateClient, Security.Certificates.BranchBoxLanCertificateClient>();
        context.Services.AddTransient<Security.Certificates.IBranchBoxLanAddressResolver, Security.Certificates.BranchBoxLanAddressResolver>();
        context.Services.TryAddTransient<Security.Certificates.BranchBoxLanCertificateChainValidator>();
        context.Services.TryAddTransient<Security.Certificates.BranchBoxLanCertificateHandshakeProbe>();
        context.Services.AddTransient<Security.Certificates.BranchBoxLanCertificateService>();
        context.Services.AddHostedService<Security.Certificates.BranchBoxLanCertificateWorker>();

        // Sertifika durumu health'te görünür; sessizce eskiyen sertifika bir sabah şubenin
        // hiçbir terminalinin bağlanamaması demektir.
        context.Services
            .AddHealthChecks()
            .AddCheck<Security.BranchBoxCertificateHealthCheck>("branchbox-lan-certificate")
            .AddCheck<Security.BranchBoxIdentityFreshnessHealthCheck>("branchbox-identity-freshness")
            .AddCheck<BranchBoxClockHealthCheck>("branchbox-clock");

        context.Services.AddAbpSwaggerGen(swaggerOptions =>
        {
            swaggerOptions.CustomSchemaIds(type => type.FullName);
        });

        ConfigureMvcOptions();
    }

    /// <summary>
    /// Kutu, bulut host'uyla AYNI istemciye ve AYNI DTO'lara hizmet eder; MVC seçeneklerinin
    /// ayrışması aynı isteğin iki host'ta farklı sonuç vermesi demektir.
    /// <para>
    /// Bu ayar olmadan, <c>&lt;Nullable&gt;enable&lt;/Nullable&gt;</c> açık olduğu için
    /// non-nullable her referans tipi parametre (ör. <c>string Filter</c>,
    /// <c>List&lt;Guid&gt; CategoryIds</c>) örtük olarak <c>[Required]</c> sayılır ve istemcinin
    /// göndermediği opsiyonel filtreler <c>400 - The Filter field is required</c> ile düşer.
    /// Kutuda POS ürün listesi bu yüzden hiç yüklenmiyordu (bkz. WebModule'deki eşi).
    /// </para>
    /// </summary>
    private void ConfigureMvcOptions()
    {
        Configure<MvcOptions>(mvcOptions =>
        {
            mvcOptions.SuppressImplicitRequiredAttributeForNonNullableReferenceTypes = true;
        });
    }

    private void ConfigureDeviceRuntime(ServiceConfigurationContext context, BranchBoxOptions boxOptions)
    {
        var configuration = context.Services.GetConfiguration();

        context.Services.Configure<SimulatedDeviceOptions>(
            configuration.GetSection(SimulatedDeviceOptions.SectionName));

        context.Services.Configure<DeviceWorkerOptions>(workerOptions =>
        {
            configuration.GetSection(DeviceWorkerOptions.SectionName).Bind(workerOptions);

            workerOptions.TenantId = boxOptions.TenantId;
            workerOptions.OrganizationUnitId = boxOptions.OrganizationUnitId;
            workerOptions.BoxId = boxOptions.BoxId ?? boxOptions.OrganizationUnitId.ToString("N");
        });

        context.Services.AddHostedService<DeviceCommandWorker>();
    }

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

        context.Services.Configure<IdentitySyncOptions>(identityOptions =>
        {
            configuration.GetSection(IdentitySyncOptions.SectionName).Bind(identityOptions);

            identityOptions.TenantId = boxOptions.TenantId;
            identityOptions.OrganizationUnitId = boxOptions.OrganizationUnitId;
            identityOptions.CloudBaseUrl = cloudOptions.Enabled ? cloudOptions.CloudBaseUrl : null;
        });

        context.Services.AddHttpClient(HttpIdentitySyncClient.HttpClientName);
        context.Services.AddHostedService<IdentitySyncWorker>();

        // Sürekli yapılandırma kanalı. Katalog/kimlikle aynı kalıp; kanalın
        // AÇIK olup olmadığına bulut karar verir (SyncSettings.ConfigurationSyncEnabled),
        // kutu her hâlükârda yoklar.
        context.Services.Configure<ConfigurationSyncOptions>(configurationOptions =>
        {
            configuration.GetSection(ConfigurationSyncOptions.SectionName).Bind(configurationOptions);

            configurationOptions.TenantId = boxOptions.TenantId;
            configurationOptions.OrganizationUnitId = boxOptions.OrganizationUnitId;
            configurationOptions.CloudBaseUrl = cloudOptions.Enabled ? cloudOptions.CloudBaseUrl : null;
        });

        context.Services.AddHttpClient(HttpConfigurationSyncClient.HttpClientName);
        context.Services.AddHostedService<ConfigurationSyncWorker>();

        // Hammadde tanımı ve reçete ailelerinin sürekli tam aynası.
        context.Services.Configure<DefinitionSyncOptions>(definitionOptions =>
        {
            configuration.GetSection(DefinitionSyncOptions.SectionName).Bind(definitionOptions);
            definitionOptions.TenantId = boxOptions.TenantId;
            definitionOptions.OrganizationUnitId = boxOptions.OrganizationUnitId;
            definitionOptions.CloudBaseUrl = cloudOptions.Enabled ? cloudOptions.CloudBaseUrl : null;
        });

        context.Services.AddHttpClient(HttpDefinitionSyncClient.HttpClientName);
        context.Services.AddHostedService<DefinitionSyncWorker>();

        ConfigureBootstrap(context, boxOptions, cloudOptions);
    }

    /// <summary>
    /// Kutu, bulut host'uyla aynı bootstrap modüllerini referanslar ama kutuda bulut istemcisi yoktur; kutu bootstrap verilerini buluttan alır. Bu nedenle kutuda yalnızca <see cref="BootstrapWorker"/> çalışır.
    /// </summary>
    private void ConfigureBootstrap(
        ServiceConfigurationContext context,
        BranchBoxOptions boxOptions,
        BranchBoxCloudAgentOptions cloudOptions)
    {
        var configuration = context.Services.GetConfiguration();

        context.Services.Configure<BootstrapSyncOptions>(bootstrapOptions =>
        {
            configuration.GetSection(BootstrapSyncOptions.SectionName).Bind(bootstrapOptions);

            bootstrapOptions.TenantId = boxOptions.TenantId;
            bootstrapOptions.OrganizationUnitId = boxOptions.OrganizationUnitId;
            bootstrapOptions.CloudBaseUrl = cloudOptions.Enabled ? cloudOptions.CloudBaseUrl : null;
        });

        context.Services.AddHttpClient(HttpBootstrapClient.HttpClientName);
        context.Services.AddHostedService<BootstrapWorker>();
    }

    /// <summary>
    /// Kutu, bulut host'uyla aynı komut senkronizasyonu modüllerini referanslar ama kutuda bulut istemcisi yoktur; kutu komutları buluta göndermez, buluttan alır. Bu nedenle kutuda yalnızca <see cref="SyncCommandWorker"/> çalışır.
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

        // Olay hattı komut yolunun bulut adresini ve kimliğini kullanır; açma bayrağı ayrıdır
        // (BranchBox:EventSync, varsayılan kapalı). Kapalıyken worker hemen çıkar.
        context.Services.AddHttpClient(Restaurant.Sync.Events.HttpSyncEventClient.HttpClientName);
        context.Services.AddHostedService<Restaurant.Sync.Events.SyncEventWorker>();
    }

    private void ConfigureBranchCommands(
        ServiceConfigurationContext context,
        BranchBoxOptions boxOptions,
        BranchBoxCloudAgentOptions cloudOptions)
    {
        var configuration = context.Services.GetConfiguration();
        context.Services.Configure<BranchCommandOptions>(commandOptions =>
        {
            configuration.GetSection(BranchCommandOptions.SectionName).Bind(commandOptions);
            commandOptions.TenantId = boxOptions.TenantId;
            commandOptions.OrganizationUnitId = boxOptions.OrganizationUnitId;
            commandOptions.CloudBaseUrl = cloudOptions.Enabled ? cloudOptions.CloudBaseUrl : null;
        });
        context.Services.AddHttpClient(HttpBranchCommandClient.HttpClientName);
        context.Services.AddSingleton<InventoryBranchCommandRegistry>();
        context.Services.AddTransient<BranchCommandExecutionService>();
        context.Services.AddHostedService<BranchCommandWorker>();
    }

    /// <summary>
    /// Kutu, bulut host'uyla aynı kimlik modüllerini referanslar ama kutuda OpenIddict sunucusu yoktur; kutu token dağıtmaz, çerez oturumu kullanır. Bu nedenle çerez ayarları burada yapılandırılır.
    /// </summary>
    /// <param name="context"></param>
    private void ConfigureLocalAuthentication(ServiceConfigurationContext context)
    {
        context.Services.ConfigureApplicationCookie(options =>
        {
            options.Cookie.Name = ".Restaurant.BranchBox.Identity";
            options.Cookie.HttpOnly = true;
            options.Cookie.SameSite = SameSiteMode.Lax;

            // Şube LAN'ı HTTPS ile sunuluyor; sertifika henüz inmemişken de giriş denenebilsin diye
            // SameAsRequest.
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

        // Sağlayıcı seçimi yapılandırmadan okunur ve varsayılan SQL Server'dır. Bu dikişin sebebi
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

        app.UseMiddleware<ApiAllowListMiddleware>();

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

        app.UseMiddleware<BranchBoxScopeMiddleware>();

        app.UseUnitOfWork();
        app.UseMiddleware<TerminalClockMiddleware>();
        app.UseDynamicClaims();
        app.UseAuthorization();

        app.UseMiddleware<BranchBoxSessionPolicyMiddleware>();
        app.UseMiddleware<SessionLockEnforcementMiddleware>();
        app.UseMiddleware<RequirePinSetupMiddleware>();

        if (env.IsDevelopment())
        {
            app.UseSwagger();
            app.UseAbpSwaggerUI(swaggerOptions =>
            {
                swaggerOptions.SwaggerEndpoint("/swagger/v1/swagger.json", "BranchBox API");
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
