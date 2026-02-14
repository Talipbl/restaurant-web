using Restaurant.Recipe.Tests;
using Microsoft.AspNetCore.Builder;
using Volo.Abp.AspNetCore.TestBase;

var builder = WebApplication.CreateBuilder();
builder.Environment.ContentRootPath = GetWebProjectContentRootPathHelper.Get("Restaurant.Recipe.csproj"); 
await builder.RunAbpModuleAsync<RecipeTestsModule>(applicationName: "Restaurant.Recipe");

public partial class TestProgram
{
}
