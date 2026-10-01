using Microsoft.EntityFrameworkCore;
using Restaurant.Products.Entities;
using Restaurant.Shared.EntityFrameworkCore;
using Volo.Abp.Data;

namespace Restaurant.Products.EntityFrameworkCore;

/// <summary>
/// OrganizationUnitFilteredDbContext'ten türeyerek, host WebDbContext ile bu context'i
/// (ör. modül testlerinde veya modül host tarafından değiştirilmediği durumlarda)
/// AYNI Organization Unit izolasyon davranışını taşır. Production'da WebDbContext bu
/// context'i [ReplaceDbContext] ile değiştirir; bu durumda bile davranış tutarlıdır
/// çünkü ikisi de aynı paylaşılan taban sınıfa dayanır.
/// </summary>
[ConnectionStringName(ProductDbProperties.ConnectionStringName)]
public class ProductDbContext : OrganizationUnitFilteredDbContext<ProductDbContext>, IProductDbContext
{
    /* Add DbSet for each Aggregate Root here. Example:
     * public DbSet<Question> Questions { get; set; }
     */

    public DbSet<Product> Products { get; set; }
    public DbSet<ProductVariant> ProductVariants { get; set; }
    public DbSet<ProductCategory> ProductCategories { get; set; }
    public DbSet<ProductOrganizationUnit> ProductOrganizationUnits { get; set; }

    public DbSet<ProductCostSnapshot> ProductCostSnapshots { get; set; }
    public DbSet<ProductVariantPrice> ProductVariantPrices { get; set; }
    public DbSet<ProductBarcode> ProductBarcodes { get; set; }
    public DbSet<ModifierGroup> ModifierGroups { get; set; }
    public DbSet<ModifierOption> ModifierOptions { get; set; }
    public DbSet<ModifierOptionOrganizationUnit> ModifierOptionOrganizationUnits { get; set; }
    public DbSet<ProductModifierGroupAssignment> ProductModifierGroupAssignments { get; set; }
    public DbSet<ProductComponent> ProductComponents { get; set; }
    public DbSet<Menu> Menus { get; set; }
    public DbSet<MenuItem> MenuItems { get; set; }
    public DbSet<Campaign> Campaigns { get; set; }
    public DbSet<Department> Departments { get; set; }

    public ProductDbContext(DbContextOptions<ProductDbContext> options)
        : base(options)
    {

    }

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);

        builder.ConfigureProduct();
    }
}
