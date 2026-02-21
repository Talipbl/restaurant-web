using Restaurant.Inventory.Tests;
using Microsoft.AspNetCore.Builder;
using Volo.Abp.AspNetCore.TestBase;

var builder = WebApplication.CreateBuilder();
builder.Environment.ContentRootPath = GetWebProjectContentRootPathHelper.Get("Restaurant.Inventory.Tests.csproj"); 
await builder.RunAbpModuleAsync<InventoryTestsModule>(applicationName: "Restaurant.Inventory.Tests");

public partial class TestProgram
{
}
