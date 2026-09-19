using Localization.Resources.AbpUi;
using Microsoft.AspNetCore.Extensions.DependencyInjection;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.OpenApi.Models;
using OpenIddict.Validation.AspNetCore;
using Restaurant.Inventory;
using Restaurant.Inventory.EntityFrameworkCore;
using Restaurant.Inventory.Permissions;
using Restaurant.Inventory.Web.Menus;
using Restaurant.Order;
using Restaurant.Order.EntityFrameworkCore;
using Restaurant.Order.Web.Menus;
using Restaurant.Products;
using Restaurant.Products.EntityFrameworkCore;
using Restaurant.Products.Permissions;
using Restaurant.Products.Web.Menus;
using Restaurant.Recipes;
using Restaurant.Recipes.EntityFrameworkCore;
using Restaurant.Recipes.Permissions;
using Restaurant.Recipes.Web.Menus;
using Restaurant.Devices;
using Restaurant.Sync;
using Restaurant.Sync.EntityFrameworkCore.ChangeFeed;
using Restaurant.Sync.Application.ChangeFeed;
using Restaurant.Shared;
using Restaurant.Shared.EntityFrameworkCore;
using Restaurant.Shared.Organizations;
using Restaurant.Shared.Security;
using Restaurant.Shared.Web.Menus;
using Restaurant.Shared.Middlewares;
using Restaurant.Shared.Web.Middlewares;
using Restaurant.Persistence.Data;
using Restaurant.Web.Data;
using Restaurant.Web.HealthChecks;
using Restaurant.Web.Localization;
using Restaurant.Web.Menus;
using Restaurant.Web.MultiTenancy;
using Restaurant.Shared.MultiTenancy;
using Restaurant.Shared.Onboarding;
using Restaurant.Web.Settings;
using System.Net;
using System.Threading.RateLimiting;
using Volo.Abp;
using Volo.Abp.Account;
using Volo.Abp.Account.Web;
using Volo.Abp.AspNetCore.MultiTenancy;
using Volo.Abp.AspNetCore.Mvc;
using Volo.Abp.AspNetCore.Mvc.Localization;
using Volo.Abp.AspNetCore.Mvc.UI.Bundling;
using Volo.Abp.AspNetCore.Mvc.UI.Theme.LeptonXLite;
using Volo.Abp.AspNetCore.Mvc.UI.Theme.LeptonXLite.Bundling;
using Volo.Abp.AspNetCore.Mvc.UI.Theme.Shared;
using Volo.Abp.AspNetCore.Mvc.UI.Theme.Shared.Toolbars;
using Volo.Abp.AspNetCore.Serilog;
using Volo.Abp.AuditLogging.EntityFrameworkCore;
using Volo.Abp.Autofac;
using Volo.Abp.AutoMapper;
using Volo.Abp.BackgroundJobs.EntityFrameworkCore;
using Volo.Abp.BackgroundWorkers;
using Volo.Abp.BlobStoring.Database.EntityFrameworkCore;
using Volo.Abp.Caching;
using Volo.Abp.Data;
using Volo.Abp.Emailing;
using Volo.Abp.EntityFrameworkCore;
using Volo.Abp.EntityFrameworkCore.SqlServer;
using Volo.Abp.FeatureManagement;
using Volo.Abp.FeatureManagement.EntityFrameworkCore;
using Volo.Abp.Features;
using Volo.Abp.Identity;
using Volo.Abp.Identity.EntityFrameworkCore;
using Volo.Abp.Identity.Web;
using Volo.Abp.Localization;
using Volo.Abp.Localization.ExceptionHandling;
using Volo.Abp.Modularity;
using Volo.Abp.MultiTenancy;
using Volo.Abp.OpenIddict;
using Volo.Abp.OpenIddict.EntityFrameworkCore;
using Volo.Abp.PermissionManagement;
using Volo.Abp.PermissionManagement.EntityFrameworkCore;
using Volo.Abp.PermissionManagement.HttpApi;
using Volo.Abp.PermissionManagement.Identity;
using Volo.Abp.PermissionManagement.OpenIddict;
using Volo.Abp.PermissionManagement.Web;
using Volo.Abp.Security.Claims;
using Volo.Abp.SettingManagement;
using Volo.Abp.SettingManagement.EntityFrameworkCore;
using Volo.Abp.SettingManagement.Web;
using Volo.Abp.SettingManagement.Web.Pages.SettingManagement;
using Volo.Abp.Studio;
using Volo.Abp.Studio.Client.AspNetCore;
using Volo.Abp.Swashbuckle;
using Volo.Abp.TenantManagement;
using Volo.Abp.TenantManagement.EntityFrameworkCore;
using Volo.Abp.TenantManagement.Web;
using Volo.Abp.UI.Navigation;
using Volo.Abp.UI.Navigation.Urls;
using Volo.Abp.Validation.Localization;
using Volo.Abp.VirtualFileSystem;
using System.Reflection;

namespace Restaurant.Web;

[DependsOn(
    // ABP Framework packages
    typeof(AbpAspNetCoreMvcModule),
    typeof(AbpAutofacModule),
    typeof(AbpAutoMapperModule),
    typeof(AbpCachingModule),
    typeof(AbpSwashbuckleModule),
    typeof(AbpAspNetCoreSerilogModule),
    typeof(AbpStudioClientAspNetCoreModule),

    // lepton-theme
    typeof(AbpAspNetCoreMvcUiLeptonXLiteThemeModule),

    // Account module packages
    typeof(AbpAccountWebOpenIddictModule),
    typeof(AbpAccountHttpApiModule),
    typeof(AbpAccountApplicationModule),
        
    // Tenant Management module packages
    typeof(AbpTenantManagementWebModule),
    typeof(AbpTenantManagementHttpApiModule),
    typeof(AbpTenantManagementApplicationModule),

    // Identity module packages
    typeof(AbpPermissionManagementDomainIdentityModule),
    typeof(AbpPermissionManagementDomainOpenIddictModule),
    typeof(AbpIdentityWebModule),
    typeof(AbpIdentityHttpApiModule),
    typeof(AbpIdentityApplicationModule),

    // Permission Management module packages
    typeof(AbpPermissionManagementWebModule),
    typeof(AbpPermissionManagementApplicationModule),
    typeof(AbpPermissionManagementHttpApiModule),

    // Feature Management module packages
    typeof(AbpFeatureManagementWebModule),
    typeof(AbpFeatureManagementHttpApiModule),
    typeof(AbpFeatureManagementApplicationModule),

    // Setting Management module packages
    typeof(AbpSettingManagementWebModule),
    typeof(AbpSettingManagementHttpApiModule),
    typeof(AbpSettingManagementApplicationModule),

    // Entity Framework Core packages for the used modules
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
    typeof(RecipeHttpApiModule),
    typeof(RecipeApplicationModule),
    typeof(RecipeApplicationContractsModule),
    typeof(InventoryHttpApiModule),
    typeof(InventoryEntityFrameworkCoreModule),
    typeof(InventoryDomainSharedModule),
    typeof(InventoryApplicationModule),
    typeof(InventoryApplicationContractsModule),
    typeof(ProductApplicationModule),
    typeof(ProductEntityFrameworkCoreModule),
    typeof(ProductApplicationContractsModule),
    typeof(ProductHttpApiModule),
    typeof(OrderDomainSharedModule),
    typeof(OrderDomainModule),
    typeof(OrderEntityFrameworkCoreModule),
    typeof(OrderApplicationModule),
    typeof(OrderApplicationContractsModule),
    typeof(OrderHttpApiModule),
    typeof(SharedDomainModule),
    typeof(SharedApplicationContractsModule),
    typeof(SharedApplicationModule),
    typeof(SharedAspNetCoreModule),
    typeof(SharedEntityFrameworkCoreModule),
    typeof(SharedHttpApiModule),
    typeof(DevicesApplicationModule),
    typeof(DevicesHttpApiModule),
    // bkz. REST-331 Faz 4 - kutu LAN sertifikası verme (ACME + Cloudflare); yalnız bulutta.
    typeof(Restaurant.Devices.Certificates.DevicesCertificatesModule),
    typeof(SyncApplicationModule),
    typeof(SyncHttpApiModule)
)]
public class WebModule : AbpModule
{
    /* Single point to enable/disable multi-tenancy */
    public const bool IsMultiTenant = true;
    public override void PreConfigureServices(ServiceConfigurationContext context)
    {
        var hostingEnvironment = context.Services.GetHostingEnvironment();
        var configuration = context.Services.GetConfiguration();

        context.Services.PreConfigure<AbpMvcDataAnnotationsLocalizationOptions>(options =>
        {
            options.AddAssemblyResource(
                typeof(WebResource)
            );
        });

        PreConfigure<OpenIddictBuilder>(builder =>
        {
            builder.AddValidation(options =>
            {
                options.AddAudiences("Web");
                options.UseLocalServer();
                options.UseAspNetCore();
            });
        });

        PreConfigure<OpenIddictServerBuilder>(builder =>
        {
            builder
                .AllowRefreshTokenFlow();
        });

        if (!hostingEnvironment.IsDevelopment())
        {
            PreConfigure<AbpOpenIddictAspNetCoreOptions>(options =>
            {
                options.AddDevelopmentEncryptionAndSigningCertificate = false;
            });

            PreConfigure<OpenIddictServerBuilder>(serverBuilder =>
            {
                serverBuilder.AddProductionEncryptionAndSigningCertificate("openiddict.pfx", configuration["AuthServer:CertificatePassPhrase"]!);
            });
        }

        WebGlobalFeatureConfigurator.Configure();
        WebModuleExtensionConfigurator.Configure();
        WebEfCoreEntityExtensionMappings.Configure();
    }

    public override void ConfigureServices(ServiceConfigurationContext context)
    {
        var hostingEnvironment = context.Services.GetHostingEnvironment();
        var configuration = context.Services.GetConfiguration();

        if (hostingEnvironment.IsDevelopment())
        {
            context.Services.Replace(ServiceDescriptor.Singleton<IEmailSender, NullEmailSender>());
        }

        // Tenant.Name'in DNS-safe slug formatında olmasını ve rezerve listedeki adları almamasını zorunlu kılar.
        context.Services.Replace(ServiceDescriptor.Transient<ITenantValidator, RestaurantTenantValidator>());

        ConfigureStudio(hostingEnvironment);
        ConfigureAuthentication(context);
        ConfigureForwardedHeaders(context.Services, configuration);
        ConfigureLegalTerms(context.Services, configuration);
        ConfigureOnboarding(context.Services, configuration);
        ConfigureMultiTenancy(hostingEnvironment, configuration);
        ConfigureUrls(configuration);
        ConfigureBundles();
        ConfigureHealthChecks(context);
        ConfigureSwagger(context.Services);
        ConfigureAutoApiControllers();
        ConfigureVirtualFiles(hostingEnvironment);
        ConfigureLocalization();
        ConfigureNavigationServices();
        ConfigureEfCore(context);
        ConfigureCookie(context);
        ConfigureCors(context.Services, configuration);
        ConfigureRateLimiting(context.Services);
        ConfigureRazorPagesAuthorization();

        Configure<Microsoft.AspNetCore.Mvc.MvcOptions>(options =>
        {
            options.SuppressImplicitRequiredAttributeForNonNullableReferenceTypes = true;
            options.ModelBinderProviders.Insert(0, new ModelBinding.InvariantNumberModelBinderProvider());
        });
    }

    private void ConfigureRazorPagesAuthorization()
    {
        Configure<RazorPagesOptions>(options =>
        {
            options.Conventions.AuthorizePage("/Shared/OrganizationUnits/Index");

            // Inventory
            options.Conventions.AuthorizePage("/Ingredients/Index", InventoryPermissions.Ingredients.Default);
            options.Conventions.AuthorizePage("/LowStockIngredients/Index", InventoryPermissions.Ingredients.View);
            options.Conventions.AuthorizePage("/Suppliers/Index", InventoryPermissions.Suppliers.Default);
            options.Conventions.AuthorizePage("/StockTransactions/Index", InventoryPermissions.StockTransactions.Default);
            options.Conventions.AuthorizePage("/PurchaseOrders/Index", ProcurementPermissions.PurchaseOrders.Default);
            options.Conventions.AuthorizePage("/GoodsReceipts/Index", ProcurementPermissions.GoodsReceipts.Default);
            options.Conventions.AuthorizePage("/OrderSuggestions/Index", ProcurementPermissions.OrderSuggestions.Default);
            options.Conventions.AuthorizePage("/StockCounts/Index", InventoryPermissions.StockCounts.Default);
            options.Conventions.AuthorizePage("/StockTransfers/Index", InventoryPermissions.StockTransfers.Default);
            options.Conventions.AuthorizePage("/ProductionOrders/Index", InventoryPermissions.ProductionOrders.Default);
            options.Conventions.AuthorizePage("/ExpiringBatches/Index", InventoryPermissions.StockBatches.View);
            options.Conventions.AuthorizePage("/CostTrend/Index", InventoryPermissions.CostReports.View);

            // Order
            options.Conventions.AuthorizePage("/Orders/Index", OrderPermissions.Orders.Default);
            options.Conventions.AuthorizePage("/Tables/Index", OrderPermissions.Tables.Default);

            // Recipe
            options.Conventions.AuthorizePage("/Recipes/Index", RecipePermissions.Recipes.Default);

            // Product (çekirdek - feature'a bağlı değil ama AYNI önceden-korumasız açık bulundu)
            options.Conventions.AuthorizePage("/Products/Index", ProductPermissions.Products.Default);
            options.Conventions.AuthorizePage("/ProductCategories/Index", ProductPermissions.ProductCategories.Default);
            options.Conventions.AuthorizePage("/ModifierGroups/Index", ProductPermissions.Products.Default);
            options.Conventions.AuthorizePage("/Menus/Index", ProductPermissions.Products.Default);
            options.Conventions.AuthorizePage("/Campaigns/Index", ProductPermissions.Products.Default);
        });
    }

    private static void ConfigureCookie(ServiceConfigurationContext context)
    {
        context.Services.ConfigureApplicationCookie(options =>
        {
            options.Cookie.Domain = null;

            options.Events.OnRedirectToLogin = ctx =>
            {
                if (ctx.Request.Path.StartsWithSegments("/api"))
                {
                    ctx.Response.StatusCode = StatusCodes.Status401Unauthorized;
                    return Task.CompletedTask;
                }

                ctx.Response.Redirect(ctx.RedirectUri);
                return Task.CompletedTask;
            };

            options.Events.OnRedirectToAccessDenied = ctx =>
            {
                if (ctx.Request.Path.StartsWithSegments("/api"))
                {
                    ctx.Response.StatusCode = StatusCodes.Status403Forbidden;
                    return Task.CompletedTask;
                }

                ctx.Response.Redirect(ctx.RedirectUri);
                return Task.CompletedTask;
            };

            // Kullanıcı oturumunu kapattığında, kullanıcıya ait session lock bilgisi de silinir.
            options.Events.OnSigningOut = async ctx =>
            {
                var userIdValue = ctx.HttpContext.User.FindFirst(AbpClaimTypes.UserId)?.Value;
                if (Guid.TryParse(userIdValue, out var userId))
                {
                    var sessionLockManager = ctx.HttpContext.RequestServices.GetRequiredService<UserSessionLockManager>();
                    await sessionLockManager.UnlockAsync(userId, ctx.HttpContext.Connection.RemoteIpAddress?.ToString());
                }
            };
        });
    }
    private static void ConfigureCors(IServiceCollection services, IConfiguration configuration)
    {
        services.AddCors(options =>
        {
            options.AddDefaultPolicy(policy =>
            {
                policy
                    .WithOrigins(configuration.GetSection("App:CorsOrigins").Get<string[]>()
                        ?? ["http://localhost:5173", "https://localhost:5173"])
                    .AllowAnyHeader()
                    .AllowAnyMethod()
                    .AllowCredentials();
            });
        });
    }

    private static void ConfigureOnboarding(IServiceCollection services, IConfiguration configuration)
    {
        services.Configure<OnboardingEnforcementOptions>(configuration.GetSection(OnboardingEnforcementOptions.SectionName));
    }

    private static void ConfigureLegalTerms(IServiceCollection services, IConfiguration configuration)
    {
        services.Configure<LegalTermsOptions>(configuration.GetSection(LegalTermsOptions.SectionName));
    }

    // "Proxy arkasında Request.Host gerçek istemci host'unu verir" ve
    // "X-Forwarded-Host güvenilmeyen bir kaynaktan geldiğinde dikkate alınmaz".
    // Dağıtım altyapısı netleştiğinde App:KnownProxies (Caddy'nin IP'si) veya
    // App:KnownNetworks MUTLAKA doldurulmalı.
    private static void ConfigureForwardedHeaders(IServiceCollection services, IConfiguration configuration)
    {
        var knownProxies = configuration.GetSection("App:KnownProxies").Get<string[]>() ?? [];
        var knownNetworks = configuration.GetSection("App:KnownNetworks").Get<string[]>() ?? [];

        services.Configure<ForwardedHeadersOptions>(options =>
        {
            options.ForwardedHeaders = ForwardedHeaders.XForwardedFor
                | ForwardedHeaders.XForwardedProto
                | ForwardedHeaders.XForwardedHost;

            if (knownProxies.Length == 0 && knownNetworks.Length == 0)
            {
                return;
            }

            options.KnownProxies.Clear();
            options.KnownIPNetworks.Clear();

            foreach (var ip in knownProxies)
            {
                if (IPAddress.TryParse(ip, out var address))
                {
                    options.KnownProxies.Add(address);
                }
            }

            foreach (var cidr in knownNetworks)
            {
                var parts = cidr.Split('/');
                if (parts.Length == 2 && IPAddress.TryParse(parts[0], out var prefix) && int.TryParse(parts[1], out var prefixLength))
                {
                    options.KnownIPNetworks.Add(new System.Net.IPNetwork(prefix, prefixLength));
                }
            }
        });
    }

    private static void ConfigureRateLimiting(IServiceCollection services)
    {
        services.AddRateLimiter(options =>
        {
            options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            options.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(context =>
            {
                // CORS preflight istekleri işlevsel API trafiği değildir. Bunları
                // sınırlamak, tarayıcıda gerçek 429 yanıtının CORS hatası olarak
                // görünmesine neden olur.
                if (HttpMethods.IsOptions(context.Request.Method))
                {
                    return RateLimitPartition.GetNoLimiter("infrastructure");
                }

                // Onboarding davetleri için ayrı bir kota uygulanır. Bu, kötü niyetli kullanıcıların 
                // onboarding davetlerini spam yapmasını önlemeye yardımcı olur.
                if (context.Request.Path.StartsWithSegments(OnboardingEnforcementPolicy.OnboardingPath))
                {
                    return RateLimitPartition.GetFixedWindowLimiter(
                        "onboarding-invite:" + (context.Connection.RemoteIpAddress?.ToString() ?? "unknown"),
                        _ => new FixedWindowRateLimiterOptions
                        {
                            PermitLimit = 10,
                            Window = TimeSpan.FromMinutes(1),
                            QueueLimit = 0,
                            AutoReplenishment = true
                        });
                }

                if (!IsExposedApplicationServiceRequest(context.Request.Path))
                {
                    return RateLimitPartition.GetNoLimiter("infrastructure");
                }

                return RateLimitPartition.GetFixedWindowLimiter(
                    context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
                    _ => new FixedWindowRateLimiterOptions
                    {
                        PermitLimit = 120,
                        Window = TimeSpan.FromMinutes(1),
                        QueueLimit = 0,
                        AutoReplenishment = true
                    });
            });
        });
    }

    // ABP/OpenIddict altyapı endpoint'leri (ör. /api/abp, /connect, Swagger ve health)
    // uygulama servislerinin API kotasını tüketmez. Yeni bir iş modülü eklendiğinde bu
    // listeye route öneki de eklenmelidir.
    private static bool IsExposedApplicationServiceRequest(PathString path) =>
        path.StartsWithSegments("/api/order")
        || path.StartsWithSegments("/api/product")
        || path.StartsWithSegments("/api/inventory")
        || path.StartsWithSegments("/api/recipe")
        || path.StartsWithSegments("/api/shared");

    private void ConfigureHealthChecks(ServiceConfigurationContext context)
    {
        context.Services.AddWebHealthChecks();
    }

    private void ConfigureStudio(IHostEnvironment hostingEnvironment)
    {
        if (hostingEnvironment.IsProduction())
        {
            Configure<AbpStudioClientOptions>(options =>
            {
                options.IsLinkEnabled = false;
            });
        }
    }

    private void ConfigureAuthentication(ServiceConfigurationContext context)
    {
        context.Services.AddHttpContextAccessor();

        context.Services.ForwardIdentityAuthenticationForBearer(OpenIddictValidationAspNetCoreDefaults.AuthenticationScheme);
        context.Services.Configure<AbpClaimsPrincipalFactoryOptions>(options =>
        {
            options.IsDynamicClaimsEnabled = true;
            // Oturum kilidi katkı sağlayıcısı SharedAspNetCoreModule'e taşındı (bkz. REST-297):
            // zorlama ara katmanıyla aynı yerde dursun ki bir host'ta biri olup diğeri olmasın.
            // Onboarding yalnız bulutta var; kutu provizyonlanmış bir şubeye kurulur.
            options.DynamicContributors.Add(typeof(OnboardingDynamicClaimsContributor));
        });
    }

    private void ConfigureMultiTenancy(IHostEnvironment hostingEnvironment, IConfiguration configuration)
    {
        Configure<AbpMultiTenancyOptions>(options =>
        {
            options.IsEnabled = IsMultiTenant;
        });

        Configure<AbpTenantResolveOptions>(options =>
        {
            var currentUserResolver = options.TenantResolvers
                .FirstOrDefault(r => r.Name == CurrentUserTenantResolveContributor.ContributorName);

            options.TenantResolvers.Clear();

            if (currentUserResolver != null)
            {
                options.TenantResolvers.Add(currentUserResolver);
            }

            var allowTenantOverrideHeaders = hostingEnvironment.IsDevelopment()
                || configuration.GetValue<bool>("App:AllowTenantOverrideHeaders");

            if (allowTenantOverrideHeaders)
            {
                options.TenantResolvers.Add(new QueryStringTenantResolveContributor());
                options.TenantResolvers.Add(new HeaderTenantResolveContributor());
                options.TenantResolvers.Add(new CookieTenantResolveContributor());
            }

            options.TenantResolvers.Add(new TenantDomainResolveContributor());

            var rootDomain = (configuration["App:RootDomain"] ?? "localhost").Trim('.', '/');
            options.TenantResolvers.Add(new DomainTenantResolveContributor($"{{0}}.{rootDomain}"));
        });
    }

    private void ConfigureUrls(IConfiguration configuration)
    {
        Configure<AppUrlOptions>(options =>
        {
            options.Applications["MVC"].RootUrl = InsertTenantPlaceholder(configuration["App:SelfUrl"] ?? string.Empty);
        });
    }

    private static string InsertTenantPlaceholder(string url)
    {
        var schemeSeparatorIndex = url.IndexOf("://", StringComparison.Ordinal);
        if (schemeSeparatorIndex < 0)
        {
            return url;
        }

        var insertAt = schemeSeparatorIndex + 3;
        return url[..insertAt] + "{0}." + url[insertAt..];
    }

    private void ConfigureBundles()
    {
        Configure<AbpBundlingOptions>(options =>
        {
            options.StyleBundles.Configure(
                LeptonXLiteThemeBundles.Styles.Global,
                bundle =>
                {
                    bundle.AddFiles("/global-styles.css");
                }
            );

            options.ScriptBundles.Configure(
                LeptonXLiteThemeBundles.Scripts.Global,
                bundle =>
                {
                    bundle.AddFiles("/global-scripts.js");
                    bundle.AddFiles("/js/ajax-forms.js");
                }
            );
        });
    }

    private void ConfigureLocalization()
    {
        Configure<AbpLocalizationOptions>(options =>
        {
            options.Resources
                .Add<WebResource>("tr")
                .AddBaseTypes(typeof(AbpValidationResource), typeof(AbpUiResource))
                .AddVirtualJson("/Localization/Web");

            options.DefaultResourceType = typeof(WebResource);
            
            options.Languages.Add(new LanguageInfo("tr", "tr", "Turkish")); 
            options.Languages.Add(new LanguageInfo("en", "en", "English"));
            options.Languages.Add(new LanguageInfo("ru", "ru", "Russian"));

        });

        Configure<AbpExceptionLocalizationOptions>(options =>
        {
            options.MapCodeNamespace("Web", typeof(WebResource));
        });
    }

    private void ConfigureVirtualFiles(IWebHostEnvironment hostingEnvironment)
    {
        Configure<AbpVirtualFileSystemOptions>(options =>
        {
            options.FileSets.AddEmbedded<WebModule>();
            if (hostingEnvironment.IsDevelopment())
            {
                /* Using physical files in development, so we don't need to recompile on changes */
                options.FileSets.ReplaceEmbeddedByPhysical<RecipeDomainSharedModule>(Path.Combine(hostingEnvironment.ContentRootPath, string.Format("..{0}..{0}modules{0}restaurant.recipe{0}Restaurant.Recipe.Domain.Shared", Path.DirectorySeparatorChar)));
                options.FileSets.ReplaceEmbeddedByPhysical<RecipeDomainModule>(Path.Combine(hostingEnvironment.ContentRootPath, string.Format("..{0}..{0}modules{0}restaurant.recipe{0}Restaurant.Recipe.Domain", Path.DirectorySeparatorChar)));
                options.FileSets.ReplaceEmbeddedByPhysical<RecipeHttpApiModule>(Path.Combine(hostingEnvironment.ContentRootPath, string.Format("..{0}..{0}modules{0}restaurant.recipe{0}Restaurant.Recipe.HttpApi", Path.DirectorySeparatorChar)));
                options.FileSets.ReplaceEmbeddedByPhysical<RecipeApplicationModule>(Path.Combine(hostingEnvironment.ContentRootPath, string.Format("..{0}..{0}modules{0}restaurant.recipe{0}Restaurant.Recipe.Application", Path.DirectorySeparatorChar)));
                options.FileSets.ReplaceEmbeddedByPhysical<RecipeApplicationContractsModule>(Path.Combine(hostingEnvironment.ContentRootPath, string.Format("..{0}..{0}modules{0}restaurant.recipe{0}Restaurant.Recipe.Application.Contracts", Path.DirectorySeparatorChar)));
                options.FileSets.ReplaceEmbeddedByPhysical<InventoryDomainSharedModule>(Path.Combine(hostingEnvironment.ContentRootPath, string.Format("..{0}..{0}modules{0}restaurant.inventory{0}Restaurant.Inventory.Domain.Shared", Path.DirectorySeparatorChar)));
                options.FileSets.ReplaceEmbeddedByPhysical<InventoryHttpApiModule>(Path.Combine(hostingEnvironment.ContentRootPath, string.Format("..{0}..{0}modules{0}restaurant.inventory{0}Restaurant.Inventory.HttpApi", Path.DirectorySeparatorChar)));
                options.FileSets.ReplaceEmbeddedByPhysical<InventoryEntityFrameworkCoreModule>(Path.Combine(hostingEnvironment.ContentRootPath, string.Format("..{0}..{0}modules{0}restaurant.inventory{0}Restaurant.Inventory.EntityFrameworkCore", Path.DirectorySeparatorChar)));
                options.FileSets.ReplaceEmbeddedByPhysical<InventoryApplicationModule>(Path.Combine(hostingEnvironment.ContentRootPath, string.Format("..{0}..{0}modules{0}restaurant.inventory{0}Restaurant.Inventory.Application", Path.DirectorySeparatorChar)));
                options.FileSets.ReplaceEmbeddedByPhysical<InventoryApplicationContractsModule>(Path.Combine(hostingEnvironment.ContentRootPath, string.Format("..{0}..{0}modules{0}restaurant.inventory{0}Restaurant.Inventory.Application.Contracts", Path.DirectorySeparatorChar)));
                options.FileSets.ReplaceEmbeddedByPhysical<OrderDomainSharedModule>(Path.Combine(hostingEnvironment.ContentRootPath, string.Format("..{0}..{0}modules{0}restaurant.order{0}Restaurant.Order.Domain.Shared", Path.DirectorySeparatorChar)));
                options.FileSets.ReplaceEmbeddedByPhysical<OrderEntityFrameworkCoreModule>(Path.Combine(hostingEnvironment.ContentRootPath, string.Format("..{0}..{0}modules{0}restaurant.order{0}Restaurant.Order.EntityFrameworkCore", Path.DirectorySeparatorChar)));
                options.FileSets.ReplaceEmbeddedByPhysical<OrderApplicationModule>(Path.Combine(hostingEnvironment.ContentRootPath, string.Format("..{0}..{0}modules{0}restaurant.order{0}Restaurant.Order.Application", Path.DirectorySeparatorChar)));
                options.FileSets.ReplaceEmbeddedByPhysical<OrderApplicationContractsModule>(Path.Combine(hostingEnvironment.ContentRootPath, string.Format("..{0}..{0}modules{0}restaurant.order{0}Restaurant.Order.Application.Contracts", Path.DirectorySeparatorChar)));
                options.FileSets.ReplaceEmbeddedByPhysical<OrderHttpApiModule>(Path.Combine(hostingEnvironment.ContentRootPath, string.Format("..{0}..{0}modules{0}restaurant.order{0}Restaurant.Order.HttpApi", Path.DirectorySeparatorChar)));
                options.FileSets.ReplaceEmbeddedByPhysical<WebModule>(hostingEnvironment.ContentRootPath);
                options.FileSets.ReplaceEmbeddedByPhysical<SharedDomainModule>(Path.Combine(hostingEnvironment.ContentRootPath, string.Format("..{0}..{0}modules{0}restaurant.shared{0}Restaurant.Shared.Domain", Path.DirectorySeparatorChar)));
                options.FileSets.ReplaceEmbeddedByPhysical<SharedEntityFrameworkCoreModule>(Path.Combine(hostingEnvironment.ContentRootPath, string.Format("..{0}..{0}modules{0}restaurant.shared{0}Restaurant.Shared.EntityFrameworkCore", Path.DirectorySeparatorChar)));
                options.FileSets.ReplaceEmbeddedByPhysical<SharedApplicationModule>(Path.Combine(hostingEnvironment.ContentRootPath, string.Format("..{0}..{0}modules{0}restaurant.shared{0}Restaurant.Shared.Application", Path.DirectorySeparatorChar)));
                options.FileSets.ReplaceEmbeddedByPhysical<SharedApplicationContractsModule>(Path.Combine(hostingEnvironment.ContentRootPath, string.Format("..{0}..{0}modules{0}restaurant.shared{0}Restaurant.Shared.Application.Contracts", Path.DirectorySeparatorChar)));
                options.FileSets.ReplaceEmbeddedByPhysical<SharedHttpApiModule>(Path.Combine(hostingEnvironment.ContentRootPath, string.Format("..{0}..{0}modules{0}restaurant.shared{0}Restaurant.Shared.HttpApi", Path.DirectorySeparatorChar)));
                options.FileSets.ReplaceEmbeddedByPhysical<SharedDomainSharedModule>(Path.Combine(hostingEnvironment.ContentRootPath, string.Format("..{0}..{0}modules{0}restaurant.shared{0}Restaurant.Shared.Domain.Shared", Path.DirectorySeparatorChar)));
            }
        });
    }

    private void ConfigureAutoApiControllers()
    {
        Configure<AbpAspNetCoreMvcOptions>(options =>
        {
            options.ConventionalControllers.Create(typeof(WebModule).Assembly);
        });
    }

    private void ConfigureSwagger(IServiceCollection services)
    {
        services.AddAbpSwaggerGen(
            options =>
            {
                options.SwaggerDoc("v1", new OpenApiInfo { Title = "Web API", Version = "v1" });
                options.DocInclusionPredicate((docName, description) => true);
                options.CustomSchemaIds(type => type.FullName);
                options.AddSecurityDefinition("Bearer", new OpenApiSecurityScheme
                {
                    Name = "Authorization",
                    Type = SecuritySchemeType.Http,
                    Scheme = "bearer",
                    BearerFormat = "JWT",
                    In = ParameterLocation.Header,
                    Description = "Enter your JWT Bearer token. Example: eyJhbGciOi..."
                });

                options.AddSecurityRequirement(new OpenApiSecurityRequirement
                {
                    {
                        new OpenApiSecurityScheme
                        {
                            Reference = new OpenApiReference
                            {
                                Type = ReferenceType.SecurityScheme,
                                Id = "Bearer"
                            }
                        },
                        Array.Empty<string>()
                    }
                });
            }
        );
    }

    private void ConfigureNavigationServices()
    {
        Configure<AbpNavigationOptions>(options =>
        {
            options.MenuContributors.Add(new WebMenuContributor());
            options.MenuContributors.Add(new ProductMenuContributor());
            options.MenuContributors.Add(new InventoryMenuContributor());
            options.MenuContributors.Add(new RecipeMenuContributor());
            options.MenuContributors.Add(new SharedMenuContributor());
            options.MenuContributors.Add(new OrderMenuContributor());
        });

        Configure<AbpToolbarOptions>(options =>
        {
            options.Contributors.Add(new WebToolbarContributor());
        });

        Configure<SettingManagementPageOptions>(options =>
        {
            options.Contributors.Add(new ProductSettingPageContributor());
            options.Contributors.Add(new InventorySettingPageContributor());
        });
    }
    
    private void ConfigureEfCore(ServiceConfigurationContext context)
    {
        // TEK kayıt: aynı DbContext için ikinci bir AddAbpDbContext çağrısı, seçeneksiz yeni bir
        // kayıt üretip ilkini geçersizleştiriyor ve somut tip konteynerde çözülemez hâle geliyordu
        // (IDbContextProvider "ComponentNotRegistered" ile patlıyordu). Şube kutusu host'u da tek
        // çağrı kullanıyor.
        context.Services.AddAbpDbContext<WebDbContext>(options =>
        {
            options.AddDefaultRepositories(includeAllEntities: true);
        });

        Configure<AbpDbContextOptions>(options =>
        {
            options.Configure(configurationContext =>
            {
                configurationContext.UseSqlServer();
            });
            // REST-328 producer yalnız bulutta çalışır. Aynı WebDbContext'i kullanan BranchBox'a
            // eklenmez; aksi hâlde inen snapshot yeniden buluta gidecek bir outbox üretirdi.
            // ABP, tipe özel Configure<T> varsa varsayılan Configure'u o tip için ÇALIŞTIRMAZ;
            // sağlayıcı burada tekrar seçilmezse WebDbContext "No database provider" ile düşer.
            options.Configure<WebDbContext>(configurationContext =>
            {
                configurationContext.UseSqlServer();
                configurationContext.DbContextOptions.AddInterceptors(
                    new SyncChangeOutboxCaptureInterceptor());
            });
        });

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

        app.UseForwardedHeaders();

        app.Map("/internal/tls/ask", askApp => askApp.Run(TlsCertificateAskEndpoint.HandleAsync));

        if (env.IsDevelopment())
        {
            app.UseDeveloperExceptionPage();
        }

        app.UseAbpRequestLocalization();

        if (!env.IsDevelopment())
        {
            app.UseErrorPage();
        }

        app.UseHttpsRedirection();

        app.UseCorrelationId();
        app.UseRouting();
        app.UseCors();
        app.UseRateLimiter();
        app.MapAbpStaticAssets();
        app.UseAbpStudioLink();
        app.UseAbpSecurityHeaders();
        app.UseAuthentication();
        app.UseAbpOpenIddictValidation();

        if (IsMultiTenant)
        {
            app.UseMultiTenancy();
            app.UseMiddleware<TenantResolutionGuardMiddleware>();
        }

        app.UseUnitOfWork();
        app.UseDynamicClaims();

        app.UseMiddleware<SessionLockEnforcementMiddleware>();

        app.UseAuthorization();

        app.UseMiddleware<CurrentOrganizationUnitMiddleware>();

        app.UseMiddleware<OnboardingEnforcementMiddleware>();

        app.UseMiddleware<RequirePinSetupMiddleware>();

        app.UseSwagger();
        app.UseAbpSwaggerUI(options =>
        {
            options.SwaggerEndpoint("/swagger/v1/swagger.json", "Web API");
        });

        app.UseAuditing();
        app.UseAbpSerilogEnrichers();
        app.UseConfiguredEndpoints(endpoints =>
        {
            endpoints.MapFallbackToFile("/app/{*path}", "app/index.html");
        });

        // Doğrulanmış özel alan adlarının günlük yeniden kontrolü.
        context.AddBackgroundWorkerAsync<TenantDomainRecheckWorker>().GetAwaiter().GetResult();
        context.AddBackgroundWorkerAsync<SyncChangeFeedProjectorWorker>().GetAwaiter().GetResult();
        context.AddBackgroundWorkerAsync<SyncChangeFeedRetentionWorker>().GetAwaiter().GetResult();
    }
}
