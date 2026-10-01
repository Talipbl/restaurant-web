using Restaurant.Inventory.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Restaurant.Products.EntityFrameworkCore.Repositories;
using Restaurant.Products.Entities;
using Volo.Abp.EntityFrameworkCore;
using Volo.Abp.EntityFrameworkCore.SqlServer;
using Volo.Abp.Modularity;
using Restaurant.Shared.EntityFrameworkCore;

namespace Restaurant.Products.EntityFrameworkCore;

[DependsOn(
    typeof(InventoryEntityFrameworkCoreModule),
    typeof(AbpEntityFrameworkCoreSqlServerModule),
    typeof(SharedEntityFrameworkCoreModule)
)]
public class ProductEntityFrameworkCoreModule : AbpModule
{
    public override void ConfigureServices(ServiceConfigurationContext context)
    {
        context.Services.AddAbpDbContext<ProductDbContext>(options =>
        {
            options.AddDefaultRepositories(includeAllEntities: true);
            options.AddRepository<Product, EfCoreProductRepository>();
            options.AddRepository<ProductCategory, EfCoreProductCategoryRepository>();
            options.AddRepository<ProductOrganizationUnit, EfCoreProductOrganizationUnitRepository>();
            options.AddRepository<ProductCostSnapshot, EfCoreProductCostSnapshotRepository>();
            options.AddRepository<ProductVariantPrice, EfCoreProductVariantPriceRepository>();
            options.AddRepository<ModifierOption, EfCoreModifierOptionRepository>();
        });
        
        Configure<AbpDbContextOptions>(options =>
        {
            options.Configure<ProductDbContext>(dbContext =>
            {
                dbContext.UseSqlServer();
            });
        });
    }
}
