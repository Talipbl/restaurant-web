using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Routing;
using Restaurant.Shared.Controllers;
using Shouldly;
using System;
using System.Linq;
using System.Reflection;
using Xunit;

namespace Restaurant.Shared.Tests.HttpApi;

/// <summary>
/// bkz. REST-325 - PIN mutasyonu ve iş günü AYARI kutudan çıkarıldı; bu test onların bulutta
/// geriye uyumlu biçimde durduğunu ölçer.
/// </summary>
public class CloudManagementRouteContract_Tests
{
    [Theory]
    [InlineData(typeof(UserPinAdminController), "POST", "api/shared/user-pin/set-initial")]
    [InlineData(typeof(UserPinAdminController), "POST", "api/shared/user-pin/change")]
    [InlineData(typeof(UserPinAdminController), "POST", "api/shared/user-pin/reset")]
    [InlineData(typeof(BusinessDayAdminController), "PUT", "api/shared/business-days/settings")]
    public void Management_Routes_Should_Stay_Available_On_The_Cloud_Host(
        Type controller, string method, string expectedTemplate)
    {
        TemplatesOf(controller, method)
            .ShouldContain(expectedTemplate,
                $"{method} {expectedTemplate} bulut host'unda kayboldu (bkz. REST-325).");
    }

    /// <summary>
    /// Kutuda kalan yüzey: PIN'in yalnız DURUMU okunabilir. Bu iddia kırılırsa kutuya PIN
    /// mutasyonu geri sızmış demektir.
    /// </summary>
    [Fact]
    public void BranchBox_UserPin_Surface_Should_Expose_Status_Only()
    {
        var writeMethods = new[] { "POST", "PUT", "PATCH", "DELETE" };

        writeMethods
            .SelectMany(method => TemplatesOf(typeof(UserPinController), method))
            .ShouldBeEmpty("PIN mutasyonu kutunun yüzeyine geri eklenmiş (bkz. REST-325).");

        TemplatesOf(typeof(UserPinController), "GET")
            .ShouldContain("api/shared/user-pin/status");
    }

    private static string[] TemplatesOf(Type controller, string httpMethod)
    {
        var prefix = controller.GetCustomAttribute<RouteAttribute>()?.Template;

        return controller
            .GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.DeclaredOnly)
            .SelectMany(m => m.GetCustomAttributes<HttpMethodAttribute>()
                .SelectMany(verb => m.GetCustomAttributes<RouteAttribute>().Any()
                    ? m.GetCustomAttributes<RouteAttribute>().Select(r => (verb, template: r.Template))
                    : new[] { (verb, template: verb.Template) })
                .Where(x => x.verb.HttpMethods.Contains(httpMethod, StringComparer.OrdinalIgnoreCase))
                .Select(x => string.IsNullOrEmpty(x.template) ? prefix ?? string.Empty : $"{prefix}/{x.template}"))
            .ToArray();
    }
}
