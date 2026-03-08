using Restaurant.Products;
using Restaurant.Inventory;
using Microsoft.Extensions.DependencyInjection;
using Volo.Abp.EntityFrameworkCore;
using Volo.Abp.EntityFrameworkCore.SqlServer;
using Volo.Abp.Modularity;

namespace Restaurant.Recipes.EntityFrameworkCore;

[DependsOn(
    typeof(ProductDomainModule),
    typeof(InventoryDomainModule),
    typeof(AbpEntityFrameworkCoreSqlServerModule)
)]
public class RecipeEntityFrameworkCoreModule : AbpModule
{
    public override void ConfigureServices(ServiceConfigurationContext context)
    {
        context.Services.AddAbpDbContext<RecipeDbContext>(options =>
        {
            options.AddDefaultRepositories(includeAllEntities: true);
            /* Add custom repositories here. Example:
             * options.AddRepository<Question, EfCoreQuestionRepository>();
             */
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
