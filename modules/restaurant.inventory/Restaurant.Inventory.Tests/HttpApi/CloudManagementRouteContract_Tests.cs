using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Routing;
using Restaurant.Inventory.Controllers;
using Shouldly;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Xunit;

namespace Restaurant.Inventory.Tests.HttpApi;

/// <summary>
/// bkz. REST-325 - stok yazma uçları şube kutusundan çıkarıldı; bu test onların BULUTTA
/// geriye uyumlu biçimde durduğunu ölçer.
///
/// <para>
/// Daraltmanın gerçek riski "uç sızdı" değil, "uç kayboldu"dur: mal kabul, sayım, transfer ve
/// satınalma akışları merkezî ekranlardan yürüyor ve bir fiil yanlış tarafta kalırsa portal
/// sessizce 404 alır. Route şablonları burada AÇIKÇA yazılıdır.
/// </para>
/// </summary>
public class CloudManagementRouteContract_Tests
{
    public static IEnumerable<object[]> ExpectedManagementRoutes()
    {
        yield return Route<StockTransactionAdminController>("POST", "api/inventory/stock-transactions");

        yield return Route<GoodsReceiptAdminController>("POST", "api/inventory/goods-receipts");

        yield return Route<PurchaseOrderAdminController>("POST", "api/inventory/purchase-orders");
        yield return Route<PurchaseOrderAdminController>("PUT", "api/inventory/purchase-orders/{id}/header");
        yield return Route<PurchaseOrderAdminController>("POST", "api/inventory/purchase-orders/{id}/lines");
        yield return Route<PurchaseOrderAdminController>("PUT", "api/inventory/purchase-orders/{id}/lines/{lineId}");
        yield return Route<PurchaseOrderAdminController>("DELETE", "api/inventory/purchase-orders/{id}/lines/{lineId}");
        yield return Route<PurchaseOrderAdminController>("DELETE", "api/inventory/purchase-orders/{id}");
        yield return Route<PurchaseOrderAdminController>("POST", "api/inventory/purchase-orders/{id}/submit-for-approval");
        yield return Route<PurchaseOrderAdminController>("POST", "api/inventory/purchase-orders/{id}/approve");
        yield return Route<PurchaseOrderAdminController>("POST", "api/inventory/purchase-orders/{id}/revert-to-draft");
        yield return Route<PurchaseOrderAdminController>("POST", "api/inventory/purchase-orders/{id}/mark-as-sent");
        yield return Route<PurchaseOrderAdminController>("POST", "api/inventory/purchase-orders/{id}/close");
        yield return Route<PurchaseOrderAdminController>("POST", "api/inventory/purchase-orders/{id}/cancel");

        yield return Route<StockCountAdminController>("POST", "api/inventory/stock-counts");
        yield return Route<StockCountAdminController>("POST", "api/inventory/stock-counts/{id}/start");
        yield return Route<StockCountAdminController>("PUT", "api/inventory/stock-counts/{id}/lines/{ingredientId}");
        yield return Route<StockCountAdminController>("POST", "api/inventory/stock-counts/{id}/approve");
        yield return Route<StockCountAdminController>("POST", "api/inventory/stock-counts/{id}/cancel");

        yield return Route<StockTransferAdminController>("POST", "api/inventory/stock-transfers");
        yield return Route<StockTransferAdminController>("POST", "api/inventory/stock-transfers/{id}/send");
        yield return Route<StockTransferAdminController>("POST", "api/inventory/stock-transfers/{id}/receive");
        yield return Route<StockTransferAdminController>("POST", "api/inventory/stock-transfers/{id}/cancel");

        yield return Route<SupplierReturnAdminController>("POST", "api/inventory/supplier-returns");

        yield return Route<ProductionOrderAdminController>("POST", "api/inventory/production-orders/preview");
        yield return Route<ProductionOrderAdminController>("POST", "api/inventory/production-orders");

        yield return Route<IngredientAdminController>("POST", "api/inventory/ingredients");
        yield return Route<IngredientAdminController>("PUT", "api/inventory/ingredients/{id}");
        yield return Route<IngredientAdminController>("DELETE", "api/inventory/ingredients/{id}");
        yield return Route<IngredientAdminController>("POST", "api/inventory/ingredients/{id}/activate");
        yield return Route<IngredientAdminController>("POST", "api/inventory/ingredients/{id}/deactivate");
        yield return Route<IngredientAdminController>("POST", "api/inventory/ingredients/{id}/unit-conversions");
        yield return Route<IngredientAdminController>("DELETE", "api/inventory/ingredients/{id}/unit-conversions/{unitCode}");

        yield return Route<SupplierAdminController>("POST", "api/inventory/suppliers");
        yield return Route<SupplierAdminController>("PUT", "api/inventory/suppliers/{id}");
        yield return Route<SupplierAdminController>("DELETE", "api/inventory/suppliers/{id}");
        yield return Route<SupplierAdminController>("POST", "api/inventory/suppliers/{id}/activate");
        yield return Route<SupplierAdminController>("POST", "api/inventory/suppliers/{id}/deactivate");
    }

    [Theory]
    [MemberData(nameof(ExpectedManagementRoutes))]
    public void Management_Routes_Should_Stay_Available_On_The_Cloud_Host(
        Type controller, string method, string expectedTemplate)
    {
        TemplatesOf(controller, method)
            .ShouldContain(expectedTemplate,
                $"{method} {expectedTemplate} bulut host'unda kayboldu. Uç {controller.Name} " +
                "üzerinde yayınlanmalı (bkz. REST-325).");
    }

    /// <summary>
    /// Tamamı buluta ait controller'lar bölünmedi; yerlerinde durduklarını doğrular.
    /// </summary>
    [Theory]
    [InlineData(typeof(AllergenController), "api/inventory/allergens")]
    [InlineData(typeof(InventorySettingsController), "api/inventory/settings")]
    [InlineData(typeof(OrderSuggestionController), "api/inventory/order-suggestions")]
    [InlineData(typeof(SupplierIngredientController), "api/inventory/supplier-ingredients")]
    public void Cloud_Only_Controllers_Should_Keep_Their_Route(Type controller, string template)
    {
        controller.GetCustomAttribute<RouteAttribute>()!.Template.ShouldBe(template);
    }

    private static object[] Route<TController>(string method, string template)
        => new object[] { typeof(TController), method, template };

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
