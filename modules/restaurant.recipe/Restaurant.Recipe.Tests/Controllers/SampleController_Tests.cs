using System.Threading.Tasks;
using Shouldly;
using Xunit;
using Restaurant.Recipe.Samples;

namespace Restaurant.Recipe.Tests.Controllers;

/* This is a demo test class to show how to test HTTP API controllers.
 * You can delete this class freely.
 *
 * See https://docs.abp.io/en/abp/latest/Testing for more about automated tests.
 */

public class ExampleController_Tests : RecipeIntegrationTestBase
{
    [Fact]
    public async Task GetAsync()
    {
        var response = await GetResponseAsObjectAsync<SampleDto>("api/Recipe/example");
        response.Value.ShouldBe(42);
    }
}