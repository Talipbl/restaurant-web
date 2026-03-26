using Volo.Abp.DependencyInjection;
using Microsoft.EntityFrameworkCore;

namespace Restaurant.Web.Data;

public class WebDbSchemaMigrator : ITransientDependency
{
    private readonly IServiceProvider _serviceProvider;

    public WebDbSchemaMigrator(
        IServiceProvider serviceProvider)
    {
        _serviceProvider = serviceProvider;
    }

    public async Task MigrateAsync()
    {
        
        /* We intentionally resolve WebMigrationsDbContext from IServiceProvider
         * (instead of directly injecting it) to properly get the connection
         * string of the current tenant in the current scope.
         *
         * WebMigrationsDbContext (not WebDbContext) is used here so that
         * runtime-only service dependencies (OU query filters, etc.) are not
         * required during the --migrate-database startup run.
         */
        await _serviceProvider
            .GetRequiredService<WebMigrationsDbContext>()
            .Database
            .MigrateAsync();

    }
}
