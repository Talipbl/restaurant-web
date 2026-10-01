using Restaurant.Recipes.Tests;
using Microsoft.AspNetCore.Builder;
using Volo.Abp.AspNetCore.TestBase;

var builder = WebApplication.CreateBuilder();
builder.Environment.ContentRootPath = GetWebProjectContentRootPathHelper.Get("Restaurant.Recipe.Tests.csproj"); 
await builder.RunAbpModuleAsync<RecipeTestsModule>(applicationName: "Restaurant.Recipe.Tests");

public partial class TestProgram
{
}
