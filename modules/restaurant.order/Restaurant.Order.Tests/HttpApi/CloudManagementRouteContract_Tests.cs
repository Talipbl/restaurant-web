using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Routing;
using Restaurant.Order.Controllers;
using Shouldly;
using System;
using System.Linq;
using System.Reflection;
using Xunit;

namespace Restaurant.Order.Tests.HttpApi;

/// <summary>
/// bkz. REST-325 - masa TANIMLAMA uçları kutudan çıkarıldı; bu test onların bulutta geriye
/// uyumlu biçimde durduğunu ölçer. Route öneki bilinçli olarak değişmedi: değişen yalnız
/// fiillerin hangi assembly'de yayınlandığıdır.
/// </summary>
public class CloudManagementRouteContract_Tests
{
    [Theory]
    [InlineData("POST", "api/order/tables")]
    [InlineData("PUT", "api/order/tables/{id}")]
    [InlineData("DELETE", "api/order/tables/{id}")]
    public void Table_Management_Routes_Should_Stay_Available_On_The_Cloud_Host(
        string method, string expectedTemplate)
    {
        TemplatesOf(typeof(TableAdminController), method)
            .ShouldContain(expectedTemplate,
                $"{method} {expectedTemplate} bulut host'unda kayboldu (bkz. REST-325).");
    }

    /// <summary>
    /// Offline satışın controller'ı BranchBox dilimine taşındı; bulut onu DependsOn ile alır,
    /// yani aynı isimle hâlâ çözülebilir olmalıdır.
    /// </summary>
    [Fact]
    public void Order_Controller_Should_Still_Be_Reachable_From_The_Cloud_Surface()
    {
        typeof(OrderController).GetCustomAttribute<RouteAttribute>()!
            .Template.ShouldBe("api/order/orders");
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
