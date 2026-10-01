using Microsoft.EntityFrameworkCore;
using Restaurant.Inventory.Entities;
using Restaurant.Shared.EntityFrameworkCore;
using Volo.Abp.Data;

namespace Restaurant.Inventory.EntityFrameworkCore;

[ConnectionStringName(InventoryDbProperties.ConnectionStringName)]
public class InventoryDbContext : OrganizationUnitFilteredDbContext<InventoryDbContext>, IInventoryDbContext
{
    public DbSet<IngredientDefinition> IngredientDefinitions { get; set; }

    public DbSet<Ingredient> Ingredients { get; set; }

    public DbSet<StockTransaction> StockTransactions { get; set; }

    public DbSet<Supplier> Suppliers { get; set; }

    public DbSet<SupplierIngredient> SupplierIngredients { get; set; }

    public DbSet<PurchaseOrder> PurchaseOrders { get; set; }

    public DbSet<GoodsReceipt> GoodsReceipts { get; set; }

    public DbSet<SupplierReturn> SupplierReturns { get; set; }

    public DbSet<StockCount> StockCounts { get; set; }

    public DbSet<StockTransfer> StockTransfers { get; set; }

    public DbSet<ProductionOrder> ProductionOrders { get; set; }

    public DbSet<StockBatch> StockBatches { get; set; }

    public DbSet<IngredientCostHistory> IngredientCostHistories { get; set; }

    public DbSet<OrderLineConsumptionPlan> OrderLineConsumptionPlans { get; set; }

    public InventoryDbContext(DbContextOptions<InventoryDbContext> options)
        : base(options)
    {
    }

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);

        builder.ConfigureInventory();
    }
}
