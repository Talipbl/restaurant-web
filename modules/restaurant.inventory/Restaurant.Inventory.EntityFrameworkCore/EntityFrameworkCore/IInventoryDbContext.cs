using Microsoft.EntityFrameworkCore;
using Restaurant.Inventory.Entities;
using Volo.Abp.Data;
using Volo.Abp.EntityFrameworkCore;

namespace Restaurant.Inventory.EntityFrameworkCore;

[ConnectionStringName(InventoryDbProperties.ConnectionStringName)]
public interface IInventoryDbContext : IEfCoreDbContext
{
    DbSet<IngredientDefinition> IngredientDefinitions { get; set; }

    DbSet<Ingredient> Ingredients { get; set; }

    DbSet<StockTransaction> StockTransactions { get; set; }

    DbSet<Supplier> Suppliers { get; set; }

    DbSet<SupplierIngredient> SupplierIngredients { get; set; }

    DbSet<PurchaseOrder> PurchaseOrders { get; set; }

    DbSet<GoodsReceipt> GoodsReceipts { get; set; }

    DbSet<SupplierReturn> SupplierReturns { get; set; }

    DbSet<StockCount> StockCounts { get; set; }

    DbSet<StockTransfer> StockTransfers { get; set; }

    DbSet<ProductionOrder> ProductionOrders { get; set; }

    DbSet<StockBatch> StockBatches { get; set; }

    DbSet<IngredientCostHistory> IngredientCostHistories { get; set; }

    DbSet<OrderLineConsumptionPlan> OrderLineConsumptionPlans { get; set; }
}
