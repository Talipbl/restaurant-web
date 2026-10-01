using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Routing;
using Restaurant.Recipes.Controllers;
using Shouldly;
using System;
using System.Linq;
using System.Reflection;
using Xunit;

namespace Restaurant.Recipes.Tests.HttpApi;

/// <summary>
/// bkz. REST-325 - reçete yazma uçları şube kutusundan çıkarıldı; bu test onların bulutta
/// geriye uyumlu biçimde durduğunu ölçer.
/// </summary>
public class CloudManagementRouteContract_Tests
{
    [Theory]
    [InlineData("POST", "api/recipes")]
    [InlineData("PUT", "api/recipes/{id}")]
    [InlineData("DELETE", "api/recipes/{id}")]
    [InlineData("POST", "api/recipes/{id}/activate")]
    [InlineData("POST", "api/recipes/{id}/deactivate")]
    [InlineData("POST", "api/recipes/{id}/update-product-cost")]
    [InlineData("PUT", "api/recipes/{id}/organization-units")]
    [InlineData("POST", "api/recipes/{id}/versions/compare")]
    public void Recipe_Management_Routes_Should_Stay_Available_On_The_Cloud_Host(
        string method, string expectedTemplate)
    {
        TemplatesOf(typeof(RecipeAdminController), method)
            .ShouldContain(expectedTemplate,
                $"{method} {expectedTemplate} bulut host'unda kayboldu (bkz. REST-325).");
    }

    /// <summary>
    /// Sürüm karşılaştırma fiilen bir SORGUDUR ama <c>POST</c> ile yayınlanıyor; bilinçli olarak
    /// bulut tarafında kaldı. Kutuda zaten erişilebilir değildi (beyaz liste yalnız
    /// <c>GET</c>'e izin veriyordu), dolayısıyla bu davranış değişikliği değildir.
    /// </summary>
    [Fact]
    public void Version_Compare_Should_Not_Be_Part_Of_The_BranchBox_Surface()
    {
        TemplatesOf(typeof(RecipeController), "POST").ShouldBeEmpty();
        TemplatesOf(typeof(RecipeController), "GET").ShouldContain("api/recipes/{id}/versions");
    }

    private static string[] TemplatesOf(Type controller, string httpMethod)
    {
        var prefix = controller.GetCustomAttribute<RouteAttribute>()?.Template;

        return controller
            .GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.DeclaredOnly)
            .SelectMany(m => m.GetCustomAttributes<HttpMethodAttribute>()
                .Where(a => a.HttpMethods.Contains(httpMethod, StringComparer.OrdinalIgnoreCase))
                .Select(a => string.IsNullOrEmpty(a.Template) ? prefix ?? string.Empty : $"{prefix}/{a.Template}"))
            .ToArray();
    }
}
