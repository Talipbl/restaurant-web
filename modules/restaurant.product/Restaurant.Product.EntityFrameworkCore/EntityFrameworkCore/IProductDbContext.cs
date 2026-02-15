using Microsoft.EntityFrameworkCore;
using Restaurant.Product.Products;
using Volo.Abp.Data;
using Volo.Abp.EntityFrameworkCore;

namespace Restaurant.Product.EntityFrameworkCore;

[ConnectionStringName(ProductDbProperties.ConnectionStringName)]
public interface IProductDbContext : IEfCoreDbContext
{
    /* Add DbSet for each Aggregate Root here. Example:
     * DbSet<Question> Questions { get; }
     */

    DbSet<Products.Product> Products { get; set; }
    DbSet<ProductCategory> ProductCategories { get; set; }
}
