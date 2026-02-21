using System;
using System.Threading.Tasks;
using Volo.Abp.Domain.Repositories;
using Xunit;

namespace Restaurant.Recipe.Tests.ApplicationServices;

public class RecipeAppService_Tests : RecipeIntegrationTestBase
{
    private readonly IRepository<Recipe> _recipeRepository;

    public RecipeAppService_Tests()
    {
        _recipeRepository = GetRequiredService<IRepository<Recipe>>();
    }

    [Fact]
    public async Task Should_Get_Recipe()
    {
        var productId = Guid.Parse("86f8e5f6-80e9-9a23-6c12-3a1f8eae15fc");

        var recipe = new Recipe(
            Guid.NewGuid(),
            productId,
            portionSize: 1,
            portionUnit: "pcs",
            name: "Margherita Pizza Reçetesi"
        );

        recipe.SetDescription("Klasik Margherita pizza tarifi - 1 adet pizza için");

        recipe.AddItem(
            ingredientId: Guid.Parse("490da8e0-96f4-94df-17eb-3a1f8eafa7bb"),
            quantity: 200,
            unitCode: "g",
            notes: "Doğranmış domates veya domates sosu"
        );

        recipe.AddItem(
            ingredientId: Guid.Parse("3088fe0f-2803-a001-0824-3a1f8eb006fd"),
            quantity: 150,
            unitCode: "g",
            notes: "Rendelenmiş mozarella"
        );

        recipe.AddItem(
            ingredientId: Guid.Parse("59583c8d-359c-968f-4cbc-3a1f8eb06d29"),
            quantity: 1,
            unitCode: "pcs",
            notes: "Orta boy hamur"
        );

        recipe.AddItem(
            ingredientId: Guid.Parse("4c3e8f75-f4fa-580d-9fe3-3a1f8eb0c2a6"),
            quantity: 10,
            unitCode: "g",
            notes: "Taze fesleğen yaprakları"
        );

        var result = await _recipeRepository.InsertAsync(recipe);

        Assert.NotNull(result);
        Assert.Equal(productId, result.ProductId);
        Assert.Equal(4, result.Items.Count);
    }
}