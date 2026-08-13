using Restaurant.Products;
using Restaurant.Inventory;
using Microsoft.Extensions.DependencyInjection;
using Restaurant.Recipes.EntityFrameworkCore.Repositories;
using Volo.Abp.EntityFrameworkCore;
using Volo.Abp.EntityFrameworkCore.SqlServer;
using Volo.Abp.Modularity;
using Restaurant.Shared.EntityFrameworkCore;

namespace Restaurant.Recipes.EntityFrameworkCore;

[DependsOn(
    typeof(ProductDomainModule),
    typeof(InventoryDomainModule),
    typeof(AbpEntityFrameworkCoreSqlServerModule),
    typeof(SharedEntityFrameworkCoreModule)
)]
public class RecipeEntityFrameworkCoreModule : AbpModule
{
    public override void ConfigureServices(ServiceConfigurationContext context)
    {
        context.Services.AddAbpDbContext<RecipeDbContext>(options =>
        {
            options.AddDefaultRepositories(includeAllEntities: true);
            options.AddRepository<Recipe, EfCoreRecipeRepository>();
            options.AddRepository<RecipeVersion, EfCoreRecipeVersionRepository>();
        });
        
        Configure<AbpDbContextOptions>(options =>
        {
            options.Configure<RecipeDbContext>(dbContext =>
            {
                dbContext.UseSqlServer();
            });
        });
    }
}
