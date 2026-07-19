using System;
using System.Reflection;
using Microsoft.AspNetCore.Authorization;
using Restaurant.Recipes.Permissions;
using Restaurant.Recipes.Services;
using Shouldly;
using Xunit;

namespace Restaurant.Recipes.Tests.ApplicationServices;

/// <summary>
/// RecipePermissions içinde Create/Update/Delete/Activate/Deactivate/CalculateCost/
/// UpdateProductCostFromRecipe için ayrı izinler tanımlı, ancak RecipeAppService'teki
/// hiçbir metotta [Authorize] uygulanmamış durumda. Bu testler izin tanımlarının gerçekten
/// AppService metotlarına bağlandığını doğruluyor; şu anki kodda TAMAMI FAIL verir.
/// </summary>
public class RecipeAppService_Authorization_Tests
{
    [Theory]
    [InlineData(nameof(RecipeAppService.CreateAsync), RecipePermissions.Recipes.Create)]
    [InlineData(nameof(RecipeAppService.UpdateAsync), RecipePermissions.Recipes.Update)]
    [InlineData(nameof(RecipeAppService.DeleteAsync), RecipePermissions.Recipes.Delete)]
    [InlineData(nameof(RecipeAppService.ActivateAsync), RecipePermissions.Recipes.Activate)]
    [InlineData(nameof(RecipeAppService.DeactivateAsync), RecipePermissions.Recipes.Deactivate)]
    [InlineData(nameof(RecipeAppService.CalculateCostAsync), RecipePermissions.Recipes.CalculateCost)]
    [InlineData(nameof(RecipeAppService.UpdateProductCostFromRecipeAsync), RecipePermissions.Recipes.UpdateProductCostFromRecipe)]
    public void RecipeAppService_Mutating_Method_Should_Require_Authorization(string methodName, string expectedPolicy)
    {
        var method = typeof(RecipeAppService).GetMethod(methodName);
        method.ShouldNotBeNull($"RecipeAppService.{methodName} bulunamadı.");

        var authorizeAttribute = method!.GetCustomAttribute<AuthorizeAttribute>();

        authorizeAttribute.ShouldNotBeNull(
            $"RecipeAppService.{methodName} bir [Authorize] attribute'una sahip değil. Beklenen policy: '{expectedPolicy}'.");

        authorizeAttribute!.Policy.ShouldBe(
            expectedPolicy,
            $"RecipeAppService.{methodName} '{authorizeAttribute.Policy}' policy'sini kullanıyor, beklenen '{expectedPolicy}'.");
    }
}
