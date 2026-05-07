using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace Restaurant.Web.Data;

public class WebMigrationsDbContextFactory : IDesignTimeDbContextFactory<WebMigrationDbContext>
{
    public WebMigrationDbContext CreateDbContext(string[] args)
    {
        WebGlobalFeatureConfigurator.Configure();
        WebModuleExtensionConfigurator.Configure();

        WebEfCoreEntityExtensionMappings.Configure();
        var configuration = BuildConfiguration();

        var builder = new DbContextOptionsBuilder<WebMigrationDbContext>()
            .UseSqlServer(configuration.GetConnectionString("Default"));

        return new WebMigrationDbContext(builder.Options);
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