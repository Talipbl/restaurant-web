using Restaurant.Inventory.Tests;
using Microsoft.AspNetCore.Builder;
using Volo.Abp.AspNetCore.TestBase;

var builder = WebApplication.CreateBuilder();
builder.Environment.ContentRootPath = GetWebProjectContentRootPathHelper.Get("Restaurant.Inventory.csproj"); 
await builder.RunAbpModuleAsync<InventoryTestsModule>(applicationName: "Restaurant.Inventory");

public partial class TestProgram
{
}
