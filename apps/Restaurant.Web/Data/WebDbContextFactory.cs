using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

using Restaurant.Persistence.Data;

namespace Restaurant.Web.Data;

public class WebDbContextFactory : IDesignTimeDbContextFactory<WebDbContext>
{
    public WebDbContext CreateDbContext(string[] args)
    {
        WebGlobalFeatureConfigurator.Configure();
        WebModuleExtensionConfigurator.Configure();

        WebEfCoreEntityExtensionMappings.Configure();
        var configuration = BuildConfiguration();

        var builder = new DbContextOptionsBuilder<WebDbContext>()
            .UseSqlServer(configuration.GetConnectionString("Default"));

        return new WebDbContext(builder.Options);
    }

    private static IConfigurationRoot BuildConfiguration()
    {
        var builder = new ConfigurationBuilder()
            .SetBasePath(Directory.GetCurrentDirectory())
            .AddJsonFile("appsettings.json", optional: false)
            .AddEnvironmentVariables();

        return builder.Build();
    }
}
