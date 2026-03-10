using Microsoft.Extensions.DependencyInjection;
using Restaurant.Shared.Data;
using Volo.Abp.Data;
using Volo.Abp.EntityFrameworkCore;
using Volo.Abp.EntityFrameworkCore.SqlServer;
using Volo.Abp.Identity.EntityFrameworkCore;
using Volo.Abp.Modularity;

namespace Restaurant.Shared.EntityFrameworkCore;

[DependsOn(
    typeof(AbpEntityFrameworkCoreSqlServerModule),
    typeof(AbpIdentityEntityFrameworkCoreModule),
    typeof(SharedDomainModule)
)]
public class SharedEntityFrameworkCoreModule : AbpModule
{
    public override void ConfigureServices(ServiceConfigurationContext context)
    {
        context.Services.AddAbpDbContext<SharedDbContext>(options =>
        {
            options.AddDefaultRepositories(includeAllEntities: true);
            /* Add custom repositories here. Example:
             * options.AddRepository<Question, EfCoreQuestionRepository>();
             */
        });
        
        Configure<AbpDbContextOptions>(options =>
        {   
            options.Configure<SharedDbContext>(dbContext =>
            {
                dbContext.UseSqlServer();
            });
        });

        Configure<AbpDataFilterOptions>(options =>
        {
            options.DefaultStates[typeof(IOrganizationUnitDataFilter)] = new DataFilterState(isEnabled: true);
        });
    }
}
