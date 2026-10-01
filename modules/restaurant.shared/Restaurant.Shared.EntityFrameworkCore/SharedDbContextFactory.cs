using System.IO;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using Microsoft.Extensions.Configuration;
using Restaurant.Shared.EntityFrameworkCore;

namespace Restaurant.Shared;

public class SharedDbContextFactory : IDesignTimeDbContextFactory<SharedDbContext>
{
    public SharedDbContext CreateDbContext(string[] args)
    {
        var builder = new DbContextOptionsBuilder<SharedDbContext>()
            .UseSqlServer(GetConnectionString());

        return new SharedDbContext(builder.Options);
    }

    private static string GetConnectionString()
    {
        var configuration = BuildConfiguration();
        return configuration.GetConnectionString("Default")!;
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