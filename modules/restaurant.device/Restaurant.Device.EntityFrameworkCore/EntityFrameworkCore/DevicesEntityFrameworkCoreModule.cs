using Microsoft.Extensions.DependencyInjection;
using Restaurant.Shared.EntityFrameworkCore;
using Volo.Abp.EntityFrameworkCore;
using Volo.Abp.EntityFrameworkCore.SqlServer;
using Volo.Abp.Modularity;

namespace Restaurant.Devices.EntityFrameworkCore;

[DependsOn(
    typeof(AbpEntityFrameworkCoreSqlServerModule),
    typeof(SharedEntityFrameworkCoreModule),
    typeof(DevicesDomainModule)
)]
public class DevicesEntityFrameworkCoreModule : AbpModule
{
    public override void ConfigureServices(ServiceConfigurationContext context)
    {
        context.Services.AddAbpDbContext<DevicesDbContext>(options =>
        {
            options.AddDefaultRepositories(includeAllEntities: true);
        });

        Configure<AbpDbContextOptions>(options =>
        {
            options.Configure<DevicesDbContext>(dbContext =>
            {
                dbContext.UseSqlServer();
            });
        });
    }
}
