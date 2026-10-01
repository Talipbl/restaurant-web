using Microsoft.EntityFrameworkCore;
using Restaurant.Products.Entities;
using Volo.Abp.Data;
using Volo.Abp.EntityFrameworkCore;

namespace Restaurant.Products.EntityFrameworkCore;

[ConnectionStringName(ProductDbProperties.ConnectionStringName)]
public interface IProductDbContext : IEfCoreDbContext
{
    /* Add DbSet for each Aggregate Root here. Example:
     * DbSet<Question> Questions { get; }
     */

    DbSet<Product> Products { get; set; }
    DbSet<ProductVariant> ProductVariants { get; set; }
    DbSet<ProductCategory> ProductCategories { get; set; }
    DbSet<ProductOrganizationUnit> ProductOrganizationUnits { get; set; }
    DbSet<ProductCostSnapshot> ProductCostSnapshots { get; set; }
    DbSet<ProductVariantPrice> ProductVariantPrices { get; set; }
    DbSet<ProductBarcode> ProductBarcodes { get; set; }
    DbSet<ModifierGroup> ModifierGroups { get; set; }
    DbSet<ModifierOption> ModifierOptions { get; set; }
    DbSet<ModifierOptionOrganizationUnit> ModifierOptionOrganizationUnits { get; set; }
    DbSet<ProductModifierGroupAssignment> ProductModifierGroupAssignments { get; set; }
    DbSet<ProductComponent> ProductComponents { get; set; }
    DbSet<Menu> Menus { get; set; }
    DbSet<MenuItem> MenuItems { get; set; }
    DbSet<Campaign> Campaigns { get; set; }
    DbSet<Department> Departments { get; set; }
}
