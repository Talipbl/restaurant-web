using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.Logging;
using Restaurant.Sync.Tests;
using Volo.Abp.AspNetCore.TestBase;

var builder = WebApplication.CreateBuilder();
builder.Logging.ClearProviders();
builder.Logging.AddConsole();
builder.Environment.ContentRootPath = GetWebProjectContentRootPathHelper.Get("Restaurant.Sync.Tests.csproj");
await builder.RunAbpModuleAsync<SyncTestsModule>(applicationName: "Restaurant.Sync.Tests");

public partial class TestProgram
{
}
