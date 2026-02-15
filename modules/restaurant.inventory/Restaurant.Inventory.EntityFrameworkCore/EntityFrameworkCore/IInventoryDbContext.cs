using Microsoft.EntityFrameworkCore;
using Restaurant.Inventory.Entities;
using Volo.Abp.Data;
using Volo.Abp.EntityFrameworkCore;

namespace Restaurant.Inventory.EntityFrameworkCore;

[ConnectionStringName(InventoryDbProperties.ConnectionStringName)]
public interface IInventoryDbContext : IEfCoreDbContext
{
    /* Add DbSet for each Aggregate Root here. Example:
     * DbSet<Question> Questions { get; }
     */
    DbSet<Ingredient> Ingredients { get; set; }
    DbSet<StockTransaction> StockTransactions { get; set; }
}
