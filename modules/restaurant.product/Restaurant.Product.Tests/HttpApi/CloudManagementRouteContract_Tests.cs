using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Routing;
using Restaurant.Products.Controllers;
using Shouldly;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Xunit;

namespace Restaurant.Products.Tests.HttpApi;

/// <summary>
/// bkz. REST-325 - yönetim uçları şube kutusundan çıkarıldı; bu test onların BULUTTA
/// <b>geriye uyumlu biçimde</b> durduğunu ölçer (ana Story'nin 3. kabul kriteri).
///
/// <para>
/// Daraltmanın gerçek riski "uç sızdı" değil, "uç kayboldu"dur: controller sınıfı ikiye
/// bölünürken bir fiil yanlış tarafta kalırsa bulut portalı sessizce 404 almaya başlar ve bu
/// ancak ekranda fark edilir. Route şablonları burada AÇIKÇA yazılıdır; sınıf adı değişse de
/// istemci sözleşmesi değişmemelidir.
/// </para>
/// </summary>
public class CloudManagementRouteContract_Tests
{
    public static IEnumerable<object[]> ExpectedManagementRoutes()
    {
        // Ürün kökü, varyant, barkod, fiyat, bileşen, modifiye ataması
        yield return Route<ProductAdminController>("POST", "api/products");
        yield return Route<ProductAdminController>("PUT", "api/products/{id}");
        yield return Route<ProductAdminController>("DELETE", "api/products/{id}");
        yield return Route<ProductAdminController>("POST", "api/products/{id}/activate");
        yield return Route<ProductAdminController>("POST", "api/products/{id}/deactivate");
        yield return Route<ProductAdminController>("POST", "api/products/variants/{id}/barcodes");
        yield return Route<ProductAdminController>("PUT", "api/products/barcodes/{barcodeId}");
        yield return Route<ProductAdminController>("DELETE", "api/products/barcodes/{barcodeId}");
        yield return Route<ProductAdminController>("POST", "api/products/barcodes/{barcodeId}/activate");
        yield return Route<ProductAdminController>("POST", "api/products/barcodes/{barcodeId}/deactivate");
        yield return Route<ProductAdminController>("POST", "api/products/{productId}/variants");
        yield return Route<ProductAdminController>("PUT", "api/products/variants/{id}");
        yield return Route<ProductAdminController>("DELETE", "api/products/variants/{id}");
        yield return Route<ProductAdminController>("POST", "api/products/variants/{id}/activate");
        yield return Route<ProductAdminController>("POST", "api/products/variants/{id}/deactivate");
        yield return Route<ProductAdminController>("PUT", "api/products/variants/{id}/branches");
        yield return Route<ProductAdminController>("POST", "api/products/variants/{id}/prices");
        yield return Route<ProductAdminController>("DELETE", "api/products/variants/prices/{priceId}");
        yield return Route<ProductAdminController>("PUT", "api/products/variants/{id}/components");
        yield return Route<ProductAdminController>("PUT", "api/products/{id}/modifier-groups");

        // Kategori ve departman
        yield return Route<ProductCategoryAdminController>("POST", "api/products/categories");
        yield return Route<ProductCategoryAdminController>("PUT", "api/products/categories/{id}");
        yield return Route<ProductCategoryAdminController>("DELETE", "api/products/categories/{id}");
        yield return Route<DepartmentAdminController>("POST", "api/products/departments");
        yield return Route<DepartmentAdminController>("PUT", "api/products/departments/{id}");
        yield return Route<DepartmentAdminController>("DELETE", "api/products/departments/{id}");

        // Şube uygunluğu ve modül ayarı
        yield return Route<ProductAvailabilityAdminController>("PUT", "api/products/{productId}/organization-units");
        yield return Route<ProductAvailabilityAdminController>("POST", "api/products/{productId}/organization-units/{organizationUnitId}");
        yield return Route<ProductAvailabilityAdminController>("DELETE", "api/products/{productId}/organization-units/{organizationUnitId}");
        yield return Route<ProductAvailabilityAdminController>("POST", "/api/products/availability/organization-unit-ids");
        yield return Route<ProductSettingsAdminController>("PUT", "api/products/settings");

        // Menü, kampanya, modifiye
        yield return Route<MenuAdminController>("POST", "api/menus");
        yield return Route<MenuAdminController>("PUT", "api/menus/{id}");
        yield return Route<MenuAdminController>("DELETE", "api/menus/{id}");
        yield return Route<CampaignAdminController>("POST", "api/campaigns");
        yield return Route<CampaignAdminController>("PUT", "api/campaigns/{id}");
        yield return Route<CampaignAdminController>("DELETE", "api/campaigns/{id}");
        yield return Route<ModifierGroupAdminController>("POST", "api/modifier-groups");
        yield return Route<ModifierGroupAdminController>("PUT", "api/modifier-groups/{id}");
        yield return Route<ModifierGroupAdminController>("DELETE", "api/modifier-groups/{id}");
        yield return Route<ModifierGroupAdminController>("PUT", "api/modifier-groups/options/{optionId}/branch-settings");
        yield return Route<ModifierGroupAdminController>("DELETE", "api/modifier-groups/options/branch-settings/{id}");
    }

    [Theory]
    [MemberData(nameof(ExpectedManagementRoutes))]
    public void Management_Routes_Should_Stay_Available_On_The_Cloud_Host(
        Type controller, string method, string expectedTemplate)
    {
        CloudRouteInspector.TemplatesOf(controller, method)
            .ShouldContain(expectedTemplate,
                $"{method} {expectedTemplate} bulut host'unda kayboldu. Uç {controller.Name} " +
                "üzerinde yayınlanmalı; aksi hâlde yönetim portalı 404 alır (bkz. REST-325).");
    }

    private static object[] Route<TController>(string method, string template)
        => new object[] { typeof(TController), method, template };
}

/// <summary>
/// Controller tipinden route şablonu çıkaran yardımcı: sınıf üstündeki <c>[Route]</c> ile
/// metot üstündeki fiil şablonunu birleştirir. <c>~/</c> ile başlayan şablonlar sınıf önekini
/// ezer (ör. toplu uygunluk sorgusu).
/// </summary>
internal static class CloudRouteInspector
{
    public static IReadOnlyList<string> TemplatesOf(Type controller, string httpMethod)
    {
        var prefix = controller.GetCustomAttribute<RouteAttribute>()?.Template;

        return controller
            .GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.DeclaredOnly)
            .SelectMany(m => m.GetCustomAttributes<HttpMethodAttribute>()
                .Where(a => a.HttpMethods.Contains(httpMethod, StringComparer.OrdinalIgnoreCase))
                .Select(a => Combine(prefix, a.Template)))
            .ToList();
    }

    private static string Combine(string? prefix, string? template)
    {
        if (template != null && template.StartsWith("~/", StringComparison.Ordinal))
        {
            return template[1..];
        }

        if (string.IsNullOrEmpty(template))
        {
            return prefix ?? string.Empty;
        }

        return string.IsNullOrEmpty(prefix) ? template : $"{prefix}/{template}";
    }
}
