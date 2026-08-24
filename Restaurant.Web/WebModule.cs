using Localization.Resources.AbpUi;
using Microsoft.AspNetCore.Extensions.DependencyInjection;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.DependencyInjection.Extensions;
using System.Threading.RateLimiting;
using Microsoft.OpenApi.Models;
using OpenIddict.Validation.AspNetCore;
using Restaurant.Inventory;
using Restaurant.Inventory.EntityFrameworkCore;
using Restaurant.Inventory.Web.Menus;
using Restaurant.Order;
using Restaurant.Order.EntityFrameworkCore;
using Restaurant.Order.Web.Menus;
using Restaurant.Products;
using Restaurant.Products.EntityFrameworkCore;
using Restaurant.Products.Web.Menus;
using Restaurant.Recipes;
using Restaurant.Recipes.EntityFrameworkCore;
using Restaurant.Recipes.Web.Menus;
using Restaurant.Shared;
using Restaurant.Shared.EntityFrameworkCore;
using Restaurant.Shared.Organizations;
using Restaurant.Shared.Security;
using Restaurant.Shared.Web.Menus;
using Restaurant.Shared.Web.Middlewares;
using Restaurant.Web.Data;
using Restaurant.Web.HealthChecks;
using Restaurant.Web.Localization;
using Restaurant.Web.Menus;
using Restaurant.Web.Settings;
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
using Volo.Abp.BlobStoring.Database.EntityFrameworkCore;
using Volo.Abp.Caching;
using Volo.Abp.Data;
using Volo.Abp.Emailing;
using Volo.Abp.EntityFrameworkCore;
using Volo.Abp.EntityFrameworkCore.SqlServer;
using Volo.Abp.FeatureManagement;
using Volo.Abp.FeatureManagement.EntityFrameworkCore;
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

namespace Restaurant.Web;

[DependsOn(
    // ABP Framework packages
    typeof(AbpAspNetCoreMvcModule),
    typeof(AbpAutofacModule),
    // ABP'nin hazır modülleri (Identity, Account, TenantManagement...) kendi iç eşlemeleri için
    // AutoMapper kullanmaya devam eder; bu çözümün kendi modülleri Mapster'a geçti.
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
    typeof(SharedEntityFrameworkCoreModule),
    typeof(SharedHttpApiModule)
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

        ConfigureStudio(hostingEnvironment);
        ConfigureAuthentication(context);
        ConfigureMultiTenancy();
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

        Configure<RazorPagesOptions>(options =>
        {
            options.Conventions.AuthorizePage("/Shared/OrganizationUnits/Index");
        });

        // DTO properties without [Required] (e.g. optional string/List fields such as
        // Description, ImageUrl, UnitConversions) would otherwise be treated as implicitly
        // required by MVC because Nullable is enabled project-wide, causing "field is
        // required" validation errors for fields that were never meant to be mandatory.
        Configure<Microsoft.AspNetCore.Mvc.MvcOptions>(options =>
        {
            options.SuppressImplicitRequiredAttributeForNonNullableReferenceTypes = true;

            // HTML5 number inputs always post period-decimal values; under the "tr" request
            // culture the default binder would otherwise misparse them (see
            // InvariantNumberModelBinderProvider for details).
            options.ModelBinderProviders.Insert(0, new Restaurant.Web.ModelBinding.InvariantNumberModelBinderProvider());
        });

        // BusinessException.Message is always sent to the client regardless of this setting -
        // ABP treats it as a user-friendly exception by design. Leave this at its default (false)
        // so raw exception details (stack traces) are never leaked to the browser; ABP's default
        // AJAX error popup (abp.jquery.js showError) displays error.details verbatim when present,
        // and this option is what populates that field for every exception, not just unhandled ones.
    }

    private static void ConfigureCookie(ServiceConfigurationContext context)
    {
        context.Services.ConfigureApplicationCookie(options =>
        {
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

            // bkz. REST-231 - "Kilit ile çıkış AYRI eylemlerdir... çıkış kilit bırakmaz". Bu tek,
            // framework düzeyindeki hook (SignOutAsync her zaman buradan geçer - Logout sayfası,
            // OpenIddict end-session akışı vb. fark etmeksizin) sayesinde çıkış her zaman kalıcı
            // kilit state'ini de temizler; aksi halde bir sonraki TAM giriş (kullanıcı adı+parola)
            // hâlâ "kilitli" görünürdü (dynamic claim DB'den okunuyor, cookie'den değil).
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
                if (HttpMethods.IsOptions(context.Request.Method)
                    || !IsExposedApplicationServiceRequest(context.Request.Path))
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
        // bkz. REST-234 - SessionLockAppService (Application katmanı) çağıranın IP'sini denetim
        // kaydı için okuyor; ASP.NET Core bunu otomatik kaydetmiyor.
        context.Services.AddHttpContextAccessor();

        context.Services.ForwardIdentityAuthenticationForBearer(OpenIddictValidationAspNetCoreDefaults.AuthenticationScheme);
        context.Services.Configure<AbpClaimsPrincipalFactoryOptions>(options =>
        {
            options.IsDynamicClaimsEnabled = true;

            // bkz. REST-231 - AbpClaimsPrincipalFactory yalnızca burada KAYITLI tipleri
            // CreateDynamicAsync'te DI'dan çözer; contributor implement etmek TEK BAŞINA yeterli DEĞİL.
            options.DynamicContributors.Add(typeof(SessionLockDynamicClaimsContributor));
        });
    }

    private void ConfigureMultiTenancy()
    {
        Configure<AbpMultiTenancyOptions>(options =>
        {
            options.IsEnabled = IsMultiTenant;
        });

        Configure<AbpTenantResolveOptions>(options =>
        {
            options.TenantResolvers.Insert(0, new QueryStringTenantResolveContributor());
            options.TenantResolvers.Insert(1, new HeaderTenantResolveContributor());
            options.TenantResolvers.Insert(2, new CookieTenantResolveContributor());
            options.AddDomainTenantResolver("{0}.localhost");
        });
    }

    private void ConfigureUrls(IConfiguration configuration)
    {
        Configure<AppUrlOptions>(options =>
        {
            options.Applications["MVC"].RootUrl = configuration["App:SelfUrl"];
        });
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
                options.FileSets.ReplaceEmbeddedByPhysical<RecipeDomainSharedModule>(Path.Combine(hostingEnvironment.ContentRootPath, string.Format("..{0}modules{0}restaurant.recipe{0}Restaurant.Recipe.Domain.Shared", Path.DirectorySeparatorChar)));
                options.FileSets.ReplaceEmbeddedByPhysical<RecipeDomainModule>(Path.Combine(hostingEnvironment.ContentRootPath, string.Format("..{0}modules{0}restaurant.recipe{0}Restaurant.Recipe.Domain", Path.DirectorySeparatorChar)));
                options.FileSets.ReplaceEmbeddedByPhysical<RecipeHttpApiModule>(Path.Combine(hostingEnvironment.ContentRootPath, string.Format("..{0}modules{0}restaurant.recipe{0}Restaurant.Recipe.HttpApi", Path.DirectorySeparatorChar)));
                options.FileSets.ReplaceEmbeddedByPhysical<RecipeApplicationModule>(Path.Combine(hostingEnvironment.ContentRootPath, string.Format("..{0}modules{0}restaurant.recipe{0}Restaurant.Recipe.Application", Path.DirectorySeparatorChar)));
                options.FileSets.ReplaceEmbeddedByPhysical<RecipeApplicationContractsModule>(Path.Combine(hostingEnvironment.ContentRootPath, string.Format("..{0}modules{0}restaurant.recipe{0}Restaurant.Recipe.Application.Contracts", Path.DirectorySeparatorChar)));
                options.FileSets.ReplaceEmbeddedByPhysical<InventoryDomainSharedModule>(Path.Combine(hostingEnvironment.ContentRootPath, string.Format("..{0}modules{0}restaurant.inventory{0}Restaurant.Inventory.Domain.Shared", Path.DirectorySeparatorChar)));
                options.FileSets.ReplaceEmbeddedByPhysical<InventoryHttpApiModule>(Path.Combine(hostingEnvironment.ContentRootPath, string.Format("..{0}modules{0}restaurant.inventory{0}Restaurant.Inventory.HttpApi", Path.DirectorySeparatorChar)));
                options.FileSets.ReplaceEmbeddedByPhysical<InventoryEntityFrameworkCoreModule>(Path.Combine(hostingEnvironment.ContentRootPath, string.Format("..{0}modules{0}restaurant.inventory{0}Restaurant.Inventory.EntityFrameworkCore", Path.DirectorySeparatorChar)));
                options.FileSets.ReplaceEmbeddedByPhysical<InventoryApplicationModule>(Path.Combine(hostingEnvironment.ContentRootPath, string.Format("..{0}modules{0}restaurant.inventory{0}Restaurant.Inventory.Application", Path.DirectorySeparatorChar)));
                options.FileSets.ReplaceEmbeddedByPhysical<InventoryApplicationContractsModule>(Path.Combine(hostingEnvironment.ContentRootPath, string.Format("..{0}modules{0}restaurant.inventory{0}Restaurant.Inventory.Application.Contracts", Path.DirectorySeparatorChar)));
                options.FileSets.ReplaceEmbeddedByPhysical<OrderDomainSharedModule>(Path.Combine(hostingEnvironment.ContentRootPath, string.Format("..{0}modules{0}restaurant.order{0}Restaurant.Order.Domain.Shared", Path.DirectorySeparatorChar)));
                options.FileSets.ReplaceEmbeddedByPhysical<OrderEntityFrameworkCoreModule>(Path.Combine(hostingEnvironment.ContentRootPath, string.Format("..{0}modules{0}restaurant.order{0}Restaurant.Order.EntityFrameworkCore", Path.DirectorySeparatorChar)));
                options.FileSets.ReplaceEmbeddedByPhysical<OrderApplicationModule>(Path.Combine(hostingEnvironment.ContentRootPath, string.Format("..{0}modules{0}restaurant.order{0}Restaurant.Order.Application", Path.DirectorySeparatorChar)));
                options.FileSets.ReplaceEmbeddedByPhysical<OrderApplicationContractsModule>(Path.Combine(hostingEnvironment.ContentRootPath, string.Format("..{0}modules{0}restaurant.order{0}Restaurant.Order.Application.Contracts", Path.DirectorySeparatorChar)));
                options.FileSets.ReplaceEmbeddedByPhysical<OrderHttpApiModule>(Path.Combine(hostingEnvironment.ContentRootPath, string.Format("..{0}modules{0}restaurant.order{0}Restaurant.Order.HttpApi", Path.DirectorySeparatorChar)));
                options.FileSets.ReplaceEmbeddedByPhysical<WebModule>(hostingEnvironment.ContentRootPath);
                options.FileSets.ReplaceEmbeddedByPhysical<SharedDomainModule>(Path.Combine(hostingEnvironment.ContentRootPath, string.Format("..{0}modules{0}restaurant.shared{0}Restaurant.Shared.Domain", Path.DirectorySeparatorChar)));
                options.FileSets.ReplaceEmbeddedByPhysical<SharedEntityFrameworkCoreModule>(Path.Combine(hostingEnvironment.ContentRootPath, string.Format("..{0}modules{0}restaurant.shared{0}Restaurant.Shared.EntityFrameworkCore", Path.DirectorySeparatorChar)));
                options.FileSets.ReplaceEmbeddedByPhysical<SharedApplicationModule>(Path.Combine(hostingEnvironment.ContentRootPath, string.Format("..{0}modules{0}restaurant.shared{0}Restaurant.Shared.Application", Path.DirectorySeparatorChar)));
                options.FileSets.ReplaceEmbeddedByPhysical<SharedApplicationContractsModule>(Path.Combine(hostingEnvironment.ContentRootPath, string.Format("..{0}modules{0}restaurant.shared{0}Restaurant.Shared.Application.Contracts", Path.DirectorySeparatorChar)));
                options.FileSets.ReplaceEmbeddedByPhysical<SharedHttpApiModule>(Path.Combine(hostingEnvironment.ContentRootPath, string.Format("..{0}modules{0}restaurant.shared{0}Restaurant.Shared.HttpApi", Path.DirectorySeparatorChar)));
                options.FileSets.ReplaceEmbeddedByPhysical<SharedDomainSharedModule>(Path.Combine(hostingEnvironment.ContentRootPath, string.Format("..{0}modules{0}restaurant.shared{0}Restaurant.Shared.Domain.Shared", Path.DirectorySeparatorChar)));
            }
        });
    }

    private void ConfigureAutoApiControllers()
    {
        Configure<AbpAspNetCoreMvcOptions>(options =>
        {
            options.ConventionalControllers.Create(typeof(WebModule).Assembly);
            //options.ConventionalControllers.Create(typeof(ProductApplicationModule).Assembly);
            //options.ConventionalControllers.Create(typeof(InventoryApplicationModule).Assembly);
            //options.ConventionalControllers.Create(typeof(RecipeApplicationModule).Assembly);
            //options.ConventionalControllers.Create(typeof(OrderApplicationModule).Assembly);
            //options.ConventionalControllers.Create(typeof(SharedApplicationModule).Assembly);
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
        context.Services.AddAbpDbContext<WebDbContext>(options =>
        {
            /* You can remove "includeAllEntities: true" to create
             * default repositories only for aggregate roots
             * Documentation: https://docs.abp.io/en/abp/latest/Entity-Framework-Core#add-default-repositories
             */
            options.AddDefaultRepositories(includeAllEntities: true);
        });

        /* Register WebMigrationsDbContext so that WebDbSchemaMigrator can
         * resolve it from the service provider during --migrate-database.
         * No default repositories are added here; runtime queries always go
         * through WebDbContext (which owns the OU query-filter logic).
         */
        context.Services.AddAbpDbContext<WebDbContext>();

        Configure<AbpDbContextOptions>(options =>
        {
            options.Configure(configurationContext =>
            {
                configurationContext.UseSqlServer();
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

        if (env.IsDevelopment())
        {
            app.UseDeveloperExceptionPage();
        }

        app.UseAbpRequestLocalization();

        if (!env.IsDevelopment())
        {
            app.UseErrorPage();
        }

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
        }

        app.UseUnitOfWork();
        app.UseDynamicClaims();

        // bkz. REST-231 - session_locked dynamic claim'i UseDynamicClaims()'ten hemen sonra,
        // UseAuthorization()'dan ÖNCE denetlenir: hem claim zaten hazır olsun hem de kilitliyken
        // authorization policy değerlendirmesi bile yapılmadan (daha erken) reddedilsin.
        app.UseMiddleware<SessionLockEnforcementMiddleware>();

        app.UseAuthorization();

        app.UseMiddleware<CurrentOrganizationUnitMiddleware>();
        app.UseMiddleware<RequirePinSetupMiddleware>();

        app.UseSwagger();
        app.UseAbpSwaggerUI(options =>
        {
            options.SwaggerEndpoint("/swagger/v1/swagger.json", "Web API");
        });

        app.UseAuditing();
        app.UseAbpSerilogEnrichers();
        app.UseConfiguredEndpoints();
    }
}
