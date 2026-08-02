using Microsoft.Extensions.DependencyInjection;
using Restaurant.Order.Domain;
using Restaurant.Order.EntityFrameworkCore.Repositories;
using Restaurant.Order.Entities;
using Restaurant.Shared.EntityFrameworkCore;
using Volo.Abp.EntityFrameworkCore;
using Volo.Abp.EntityFrameworkCore.SqlServer;
using Volo.Abp.Modularity;
using OrderEntity = Restaurant.Order.Entities.Order;

namespace Restaurant.Order.EntityFrameworkCore;

[DependsOn(
    typeof(OrderDomainModule),
    typeof(AbpEntityFrameworkCoreSqlServerModule),
    typeof(SharedEntityFrameworkCoreModule)
)]
public class OrderEntityFrameworkCoreModule : AbpModule
{
    public override void ConfigureServices(ServiceConfigurationContext context)
    {
        context.Services.AddAbpDbContext<OrderDbContext>(options =>
        {
            options.AddDefaultRepositories(includeAllEntities: true);
            options.AddRepository<OrderEntity, EfCoreOrderRepository>();
            options.AddRepository<Table, EfCoreTableRepository>();
        });

        Configure<AbpDbContextOptions>(options =>
        {
            options.Configure<OrderDbContext>(dbContext =>
            {
                dbContext.UseSqlServer();
            });
        });
    }
}
