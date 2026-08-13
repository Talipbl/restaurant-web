using Microsoft.Extensions.DependencyInjection;
using Restaurant.Inventory.Entities;
using Restaurant.Inventory.EntityFrameworkCore.Repositories;
using Restaurant.Shared.EntityFrameworkCore;
using Volo.Abp.EntityFrameworkCore;
using Volo.Abp.EntityFrameworkCore.SqlServer;
using Volo.Abp.Modularity;

namespace Restaurant.Inventory.EntityFrameworkCore;

[DependsOn(
    typeof(AbpEntityFrameworkCoreSqlServerModule), 
    typeof(SharedEntityFrameworkCoreModule)
)]
public class InventoryEntityFrameworkCoreModule : AbpModule
{
    public override void ConfigureServices(ServiceConfigurationContext context)
    {
        context.Services.AddAbpDbContext<InventoryDbContext>(options =>
        {
            options.AddDefaultRepositories(includeAllEntities: true);
            options.AddRepository<Ingredient, EfCoreIngredientRepository>();
            options.AddRepository<IngredientDefinition, EfCoreIngredientDefinitionRepository>();
            options.AddRepository<Supplier, EfCoreSupplierRepository>();
            options.AddRepository<SupplierIngredient, EfCoreSupplierIngredientRepository>();
            options.AddRepository<PurchaseOrder, EfCorePurchaseOrderRepository>();
            options.AddRepository<GoodsReceipt, EfCoreGoodsReceiptRepository>();
            options.AddRepository<StockCount, EfCoreStockCountRepository>();
            options.AddRepository<StockTransfer, EfCoreStockTransferRepository>();
            options.AddRepository<StockTransaction, EfCoreStockTransactionRepository>();
            options.AddRepository<ProductionOrder, EfCoreProductionOrderRepository>();
            options.AddRepository<StockBatch, EfCoreStockBatchRepository>();
            options.AddRepository<IngredientCostHistory, EfCoreIngredientCostHistoryRepository>();
        });
        
        Configure<AbpDbContextOptions>(options =>
        {
            options.Configure<InventoryDbContext>(dbContext =>
            {
                dbContext.UseSqlServer();
            });
        });
    }
}
