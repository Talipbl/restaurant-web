using Microsoft.AspNetCore.Builder;
using Restaurant.Devices.Tests;
using Volo.Abp.AspNetCore.TestBase;

var builder = WebApplication.CreateBuilder();
builder.Environment.ContentRootPath = GetWebProjectContentRootPathHelper.Get("Restaurant.Device.Tests.csproj");
await builder.RunAbpModuleAsync<DevicesTestsModule>(applicationName: "Restaurant.Device.Tests");

public partial class TestProgram
{
}
