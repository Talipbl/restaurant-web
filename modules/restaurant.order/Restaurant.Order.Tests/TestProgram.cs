using Restaurant.Order.Tests;
using Microsoft.AspNetCore.Builder;
using Volo.Abp.AspNetCore.TestBase;

var builder = WebApplication.CreateBuilder();
builder.Environment.ContentRootPath = GetWebProjectContentRootPathHelper.Get("Restaurant.Order.Tests.csproj");
await builder.RunAbpModuleAsync<OrderTestsModule>(applicationName: "Restaurant.Order.Tests");

public partial class TestProgram
{
}
