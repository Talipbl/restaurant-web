using Microsoft.EntityFrameworkCore;
using Restaurant.Inventory.Entities;
using Restaurant.Inventory.EntityFrameworkCore;
using Restaurant.Products.Entities;
using Restaurant.Products.EntityFrameworkCore;
using Restaurant.Recipes;
using Restaurant.Recipes.EntityFrameworkCore;
using Restaurant.Shared.EntityFrameworkCore;
using Volo.Abp.AuditLogging.EntityFrameworkCore;
using Volo.Abp.BackgroundJobs.EntityFrameworkCore;
using Volo.Abp.BlobStoring.Database.EntityFrameworkCore;
using Volo.Abp.EntityFrameworkCore;
using Volo.Abp.FeatureManagement.EntityFrameworkCore;
using Volo.Abp.Identity.EntityFrameworkCore;
using Volo.Abp.OpenIddict.EntityFrameworkCore;
using Volo.Abp.PermissionManagement.EntityFrameworkCore;
using Volo.Abp.SettingManagement.EntityFrameworkCore;
using Volo.Abp.TenantManagement.EntityFrameworkCore;

namespace Restaurant.Web.Data;

/* This context is used ONLY for EF Core migrations and the --migrate-database
 * startup command. It does NOT carry runtime-only services (OU filters, etc.)
 * and therefore avoids "service not registered" errors at design-time.
 *
 * The [ReplaceDbContext] attribute is intentionally absent so that ABP's
 * runtime DI continues to route IInventoryDbContext / IRecipeDbContext /
 * IProductDbContext / ISharedDbContext to WebDbContext (which owns the OU
 * query-filter logic).
 */
public class WebMigrationsDbContext : AbpDbContext<WebMigrationsDbContext>,
    IInventoryDbContext,
    IRecipeDbContext,
    IProductDbContext,
    ISharedDbContext
{

    public const string DbTablePrefix = "App";
    public const string DbSchema = null;

    // Define a DbSet for each entity of the application
    public DbSet<Ingredient> Ingredients { get; set; }
    public DbSet<StockTransaction> StockTransactions { get; set; }

    public DbSet<Recipe> Recipes { get; set; }

    public DbSet<Product> Products { get; set; }
    public DbSet<ProductCategory> ProductCategories { get; set; }

    public WebMigrationsDbContext(DbContextOptions<WebMigrationsDbContext> options)
        : base(options)
    {
    }

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);

        builder.ConfigureInventory();
        builder.ConfigureRecipe();
        builder.ConfigureProduct();
        builder.ConfigureShared();

        /* Include modules to your migration db context */

        builder.ConfigureSettingManagement();
        builder.ConfigureBackgroundJobs();
        builder.ConfigureAuditLogging();
        builder.ConfigureFeatureManagement();
        builder.ConfigurePermissionManagement();
        builder.ConfigureBlobStoring();
        builder.ConfigureIdentity();
        builder.ConfigureOpenIddict();
        builder.ConfigureTenantManagement();

        /* Configure your own entities here */
    }
}