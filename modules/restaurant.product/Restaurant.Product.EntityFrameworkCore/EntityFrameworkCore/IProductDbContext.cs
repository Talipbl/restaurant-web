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
    DbSet<ProductCategory> ProductCategories { get; set; }
    DbSet<ProductOrganizationUnit> ProductOrganizationUnits { get; set; }
    DbSet<ProductCostSnapshot> ProductCostSnapshots { get; set; }
}
