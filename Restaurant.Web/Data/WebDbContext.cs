using Microsoft.EntityFrameworkCore;
using Restaurant.Inventory.Entities;
using Restaurant.Inventory.EntityFrameworkCore;
using Restaurant.Product.Entities;
using Restaurant.Product.EntityFrameworkCore;
using Restaurant.Recipe.EntityFrameworkCore;
using Volo.Abp.AuditLogging.EntityFrameworkCore;
using Volo.Abp.BackgroundJobs.EntityFrameworkCore;
using Volo.Abp.BlobStoring.Database.EntityFrameworkCore;
using Volo.Abp.DependencyInjection;
using Volo.Abp.EntityFrameworkCore;
using Volo.Abp.FeatureManagement.EntityFrameworkCore;
using Volo.Abp.Identity.EntityFrameworkCore;
using Volo.Abp.OpenIddict.EntityFrameworkCore;
using Volo.Abp.PermissionManagement.EntityFrameworkCore;
using Volo.Abp.SettingManagement.EntityFrameworkCore;
using Volo.Abp.TenantManagement.EntityFrameworkCore;

namespace Restaurant.Web.Data;

[ReplaceDbContext(
    typeof(IInventoryDbContext),
    typeof(IRecipeDbContext),
    typeof(IProductDbContext))]
public class WebDbContext : AbpDbContext<WebDbContext>, 
    IInventoryDbContext, 
    IRecipeDbContext,
    IProductDbContext
{
    
    public const string DbTablePrefix = "App";
    public const string DbSchema = null;

    // Define a DbSet for each entity of the application
    public DbSet<Ingredient> Ingredients { get; set; }
    public DbSet<StockTransaction> StockTransactions { get; set; }

    public DbSet<Recipe.Recipe> Recipes { get; set; }

    public DbSet<Product.Entities.Product> Products { get; set; }
    public DbSet<ProductCategory> ProductCategories { get; set; }

    public WebDbContext(DbContextOptions<WebDbContext> options)
        : base(options)
    {
    }

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);

        builder.ConfigureInventory();
        builder.ConfigureRecipe();
        builder.ConfigureProduct();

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

