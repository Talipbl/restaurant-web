using Restaurant.Shared.Tests;
using Microsoft.AspNetCore.Builder;
using System.IO;
using System.Reflection;
using Volo.Abp.AspNetCore.TestBase;

var builder = WebApplication.CreateBuilder();
builder.Environment.ContentRootPath = GetWebProjectContentRootPathHelper.Get("Restaurant.Shared.Tests.csproj");
await builder.RunAbpModuleAsync<SharedTestsModule>(applicationName: "Restaurant.Shared.Tests");

public partial class TestProgram
{
}
