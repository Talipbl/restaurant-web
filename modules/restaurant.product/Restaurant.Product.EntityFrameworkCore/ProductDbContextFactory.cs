using System.IO;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using Microsoft.Extensions.Configuration;
using Restaurant.Products.EntityFrameworkCore;

namespace Restaurant.Products;

public class ProductDbContextFactory : IDesignTimeDbContextFactory<ProductDbContext>
{
    public ProductDbContext CreateDbContext(string[] args)
    {
        var builder = new DbContextOptionsBuilder<ProductDbContext>()
            .UseSqlServer(GetConnectionString());

        return new ProductDbContext(builder.Options);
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