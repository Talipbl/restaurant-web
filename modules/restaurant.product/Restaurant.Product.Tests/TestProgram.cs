using Restaurant.Product.Tests;
using Microsoft.AspNetCore.Builder;
using Volo.Abp.AspNetCore.TestBase;

var builder = WebApplication.CreateBuilder();
builder.Environment.ContentRootPath = GetWebProjectContentRootPathHelper.Get("Restaurant.Product.csproj"); 
await builder.RunAbpModuleAsync<ProductTestsModule>(applicationName: "Restaurant.Product");

public partial class TestProgram
{
}
