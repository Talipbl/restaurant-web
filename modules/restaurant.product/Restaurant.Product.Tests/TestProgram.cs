using Restaurant.Products.Tests;
using Microsoft.AspNetCore.Builder;
using System.IO;
using System.Reflection;
using Volo.Abp.AspNetCore.TestBase;

var builder = WebApplication.CreateBuilder();
builder.Environment.ContentRootPath = GetWebProjectContentRootPathHelper.Get("Restaurant.Product.Tests.csproj");
await builder.RunAbpModuleAsync<ProductTestsModule>(applicationName: "Restaurant.Product.Tests");

public partial class TestProgram
{
}
