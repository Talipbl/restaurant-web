using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.ActionConstraints;
using Microsoft.AspNetCore.Mvc.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;
using Xunit;

namespace Restaurant.BranchBox.Tests;

/// <summary>
/// bkz. REST-325 - kutunun HTTP yüzeyinin SÖZLEŞME testi.
///
/// <para>
/// Bu test route tablosunu kutunun kendi sürecinden okur; yani ölçtüğü şey "beyaz liste ne
/// diyor" değil, <b>hangi uç noktalar fiilen yayınlanmış</b>. Aradaki fark REST-325'in bütün
/// gerekçesidir: <c>ApiAllowListMiddleware</c> önek bazlıydı ve <c>/api/products</c> beyaz
/// listede olduğu için altındaki 19 yazma fiili de LAN'a açıktı. Bu yazmaların hiçbiri
/// <c>[SyncCommand]</c> taşımadığından buluta hiç gitmiyor, iki veritabanı kalıcı olarak
/// ayrışıyordu.
/// </para>
///
/// <para>
/// Test projesi yalnız <c>Restaurant.BranchBox</c>'ı referanslar; bu bilinçlidir. Yönetim
/// controller'ları artık kutunun sürecine hiç girmediği için buradan görünmezler — testin
/// bakış açısı şubedeki bir istemcininkiyle aynıdır.
/// </para>
/// </summary>
public class BranchBoxRouteContract_Tests : BranchBoxIntegrationTestBase
{
    /// <summary>
    /// Kutuda YALNIZ OKUNABİLİR olması gereken yönetim kaynakları. Bu öneklerin altında
    /// yayınlanmış tek bir yazma fiili bile bulut otoritesindeki veriyi şubede çatallayabilir.
    /// </summary>
    public static readonly string[] ReadOnlyResourcePrefixes =
    {
        // Katalog ve kimlik
        "api/products",
        "api/menus",
        "api/campaigns",
        "api/modifier-groups",
        "api/order/tables",
        "api/shared/user-pin",
        "api/shared/business-days/settings",

        // Stok ve reçete: REST-329 ile açıkça listelenen operasyonlar dışında yönetim
        // yazmaları hâlâ kapalıdır.
        "api/inventory/stock-transactions",
        "api/inventory/goods-receipts",
        "api/inventory/purchase-orders",
        "api/inventory/stock-counts",
        "api/inventory/stock-transfers",
        "api/inventory/supplier-returns",
        "api/inventory/production-orders",
        "api/inventory/ingredients",
        "api/inventory/suppliers",
        "api/inventory/cost-reports",
        "api/recipes"
    };

    /// <summary>
    /// Kutuda HİÇ yayınlanmaması gereken kaynaklar: bu controller'ların tamamı buluta aittir ve
    /// okuma yüzeyleri bile şubede bir karşılık taşımaz.
    /// </summary>
    public static readonly string[] CloudOnlyResourcePrefixes =
    {
        "api/inventory/allergens",
        "api/inventory/settings",
        "api/inventory/order-suggestions",
        "api/inventory/supplier-ingredients",
        "api/order-admin/orders"
    };

    private static readonly string[] WriteMethods =
    {
        HttpMethods.Post, HttpMethods.Put, HttpMethods.Patch, HttpMethods.Delete
    };

    private static readonly (string Template, string Method)[] InventoryOperationalWrites =
    {
        ("api/inventory/goods-receipts", "POST"),
        ("api/inventory/stock-counts", "POST"),
        ("api/inventory/stock-counts/{id}/start", "POST"),
        ("api/inventory/stock-counts/{id}/lines/{ingredientId}", "PUT"),
        ("api/inventory/stock-counts/{id}/approve", "POST"),
        ("api/inventory/stock-counts/{id}/cancel", "POST"),
        ("api/inventory/production-orders/preview", "POST"),
        ("api/inventory/production-orders", "POST"),
        ("api/inventory/stock-transactions", "POST"),
        ("api/inventory/supplier-returns", "POST"),
        ("api/inventory/stock-transfers", "POST"),
        ("api/inventory/stock-transfers/{id}/send", "POST"),
        ("api/inventory/stock-transfers/{id}/receive", "POST"),
        ("api/inventory/stock-transfers/{id}/cancel", "POST")
    };

    /// <summary>
    /// Kabul kriteri 1: ürün, varyant, fiyat, barkod, şube uygunluğu, kategori, departman, menü,
    /// kampanya, modifiye, masa, iş günü ayarı ve PIN yönetimine ait hiçbir yazma ucu kutuda
    /// yayınlanmaz. Yasaklı uçlardan biri yeniden eklenirse bu test CI'da kırılır.
    /// </summary>
    [Fact]
    public void BranchBox_Should_Not_Publish_Management_Write_Endpoints()
    {
        var offenders = PublishedRoutes()
            .Where(route => route.Methods.Any(m => WriteMethods.Contains(m, StringComparer.OrdinalIgnoreCase)))
            .Where(route => ReadOnlyResourcePrefixes.Any(prefix => IsUnder(route.Template, prefix)))
            .Where(route => !InventoryOperationalWrites.Any(allowed =>
                string.Equals(allowed.Template, route.Template, StringComparison.OrdinalIgnoreCase) &&
                route.Methods.Contains(allowed.Method, StringComparer.OrdinalIgnoreCase)))
            .Select(route => $"{string.Join('/', route.Methods)} /{route.Template}")
            .OrderBy(x => x)
            .ToList();

        offenders.ShouldBeEmpty(
            "Kutuda yayınlanmaması gereken yönetim yazma uçları bulundu. Bu uçlar buluta replay " +
            "edilmiyor; şubede yapılan değişiklik bulut veritabanıyla kalıcı olarak ayrışır. " +
            "Uç noktayı ilgili modülün BranchBox olmayan HttpApi projesine taşıyın (bkz. REST-325): " +
            string.Join(", ", offenders));
    }

    [Theory]
    [MemberData(nameof(OperationalInventoryWriteData))]
    public void BranchBox_Should_Publish_Operational_Inventory_Writes(string template, string method)
    {
        PublishedRoutes().Any(route =>
                string.Equals(route.Template, template, StringComparison.OrdinalIgnoreCase) &&
                route.Methods.Contains(method, StringComparer.OrdinalIgnoreCase))
            .ShouldBeTrue($"Operasyonel stok ucu yayınlanmıyor: {method} /{template}");
    }

    public static IEnumerable<object[]> OperationalInventoryWriteData() =>
        InventoryOperationalWrites.Select(x => new object[] { x.Template, x.Method });

    /// <summary>
    /// Tamamı buluta ait kaynaklar kutuda hiç map'lenmez — okuma dahil. Bunlar için beyaz liste
    /// zaten sessizdi (hiçbir öneki yoktu), yani tek koruma "map'lenmiş ama 404" idi; artık
    /// controller kutunun sürecine hiç girmiyor.
    /// </summary>
    [Fact]
    public void BranchBox_Should_Not_Publish_Cloud_Only_Resources_At_All()
    {
        var offenders = PublishedRoutes()
            .Where(route => CloudOnlyResourcePrefixes.Any(prefix => IsUnder(route.Template, prefix)))
            .Select(route => $"{string.Join('/', route.Methods)} /{route.Template}")
            .OrderBy(x => x)
            .ToList();

        offenders.ShouldBeEmpty(
            "Yalnız buluta ait uç noktalar kutuda yayınlanmış: " + string.Join(", ", offenders));
    }

    /// <summary>
    /// Kabul kriteri 2: POS'un ihtiyaç duyduğu okuma uçları çalışmaya devam eder. Daraltmanın
    /// arıza yönü "yönetim ucu sızar" değil, "satış ucu sessizce kayboldu"dur; bu test o yönü
    /// ölçer.
    /// </summary>
    [Theory]
    [InlineData("api/products")]
    [InlineData("api/products/{id}")]
    [InlineData("api/products/lookup")]
    [InlineData("api/products/categories")]
    [InlineData("api/products/departments")]
    [InlineData("api/products/settings")]
    [InlineData("api/products/barcodes/lookup")]
    [InlineData("api/products/{id}/modifier-groups-for-branch")]
    [InlineData("api/menus")]
    [InlineData("api/campaigns")]
    [InlineData("api/modifier-groups")]
    [InlineData("api/order/tables")]
    [InlineData("api/shared/user-pin/status")]
    [InlineData("api/shared/business-days/settings")]
    // Aktarılan stok ve reçete geçmişi (bkz. REST-319)
    [InlineData("api/inventory/stock-transactions")]
    [InlineData("api/inventory/goods-receipts")]
    [InlineData("api/inventory/goods-receipts/{id}")]
    [InlineData("api/inventory/purchase-orders")]
    [InlineData("api/inventory/stock-counts")]
    [InlineData("api/inventory/stock-transfers")]
    [InlineData("api/inventory/supplier-returns/summary-by-supplier")]
    [InlineData("api/inventory/production-orders/producible-recipes")]
    [InlineData("api/inventory/ingredients")]
    [InlineData("api/inventory/ingredients/low-stock")]
    [InlineData("api/inventory/ingredients/expiring-batches")]
    [InlineData("api/inventory/suppliers")]
    [InlineData("api/inventory/suppliers/lookup")]
    [InlineData("api/inventory/cost-reports/most-inflated-ingredients")]
    [InlineData("api/recipes")]
    [InlineData("api/recipes/{id}")]
    [InlineData("api/recipes/{id}/cost")]
    [InlineData("api/recipes/{id}/versions")]
    public void BranchBox_Should_Still_Publish_Pos_Read_Endpoints(string template)
    {
        PublishedRoutes()
            .Any(route =>
                string.Equals(route.Template, template, StringComparison.OrdinalIgnoreCase)
                && route.Methods.Contains(HttpMethods.Get, StringComparer.OrdinalIgnoreCase))
            .ShouldBeTrue($"POS için gereken GET /{template} kutuda yayınlanmıyor.");
    }

    /// <summary>
    /// Offline satışın kendisi kutunun otoritesindedir ve daraltmadan etkilenmemelidir.
    /// </summary>
    [Theory]
    [InlineData("api/order/orders", "POST")]
    [InlineData("api/order/orders/{id}/lines", "POST")]
    [InlineData("api/order/orders/{id}/payments", "POST")]
    [InlineData("api/order/orders/{id}/close", "POST")]
    [InlineData("api/shared/business-days/open", "POST")]
    [InlineData("api/shared/business-days/close", "POST")]
    [InlineData("api/shared/cash-sessions/open", "POST")]
    public void BranchBox_Should_Still_Publish_Offline_Sales_Endpoints(string template, string method)
    {
        PublishedRoutes()
            .Any(route =>
                string.Equals(route.Template, template, StringComparison.OrdinalIgnoreCase)
                && route.Methods.Contains(method, StringComparer.OrdinalIgnoreCase))
            .ShouldBeTrue($"Offline satış için gereken {method} /{template} kutuda yayınlanmıyor.");
    }

    /// <summary>
    /// bkz. REST-331 - beyaz liste ile FİİLÎ route tablosunun aynı şeyi söylemesi.
    ///
    /// <para>
    /// <c>ApiAllowListMiddleware</c> listede olmayan yolu 404'e düşürür; listede OLAN ama
    /// controller'ı kutuda map'lenmemiş bir yol da 404 döner. İki 404 dışarıdan ayırt edilemez,
    /// dolayısıyla beyaz liste tek başına "bu uç kutuda var" demenin kanıtı DEĞİLDİR ve zamanla
    /// niyet ile gerçek sessizce ayrışır.
    /// </para>
    ///
    /// <para>
    /// Sahadaki iki örnek: <c>/api/shared/day-end-reports</c> listedeydi ama
    /// <c>DayEndReportController</c> yalnız bulut dilimindeydi; <c>/api/shared/cash-sessions</c>
    /// önekinin altındaki <c>report</c> uçları da aynı durumdaydı. İkisi de UI'da "Kayıt
    /// Bulunamadı" olarak göründü ve ancak ekran ekran gezilerek bulundu. Bu test ikisini de
    /// ilk gün yakalardı.
    /// </para>
    ///
    /// <para>
    /// Dikkat: burada ölçülen şey önekin <b>bir şey kapsadığı</b>dır, tüm alt yollarının
    /// yayınlandığı değil. Önek bazlı bir listenin doğal sınırı budur.
    /// </para>
    /// </summary>
    [Fact]
    public void Allow_Listed_Prefixes_Should_Have_A_Published_Route()
    {
        var options = new BranchBoxOptions();
        var routes = PublishedRoutes();

        var orphans = options.AllowedApiPrefixes
            .Concat(options.ReadOnlyApiPrefixes)
            // Çerçeve ucu; controller değil, ABP'nin kendi endpoint'i.
            .Where(prefix => !prefix.Equals("/api/abp/application-configuration", StringComparison.OrdinalIgnoreCase))
            .Where(prefix => !routes.Any(route => IsUnder(route.Template, prefix.TrimStart('/'))))
            .OrderBy(x => x, StringComparer.Ordinal)
            .ToList();

        orphans.ShouldBeEmpty(
            "Beyaz listede olup kutuda HİÇ route'u olmayan önek(ler) var. Bu önekler 404 döner ve " +
            "bu 404, listede olmayan bir yolun 404'ünden ayırt edilemez. Ya controller'ı kutu " +
            "dilimine taşıyın ya da öneki listeden çıkarın: " + string.Join(", ", orphans));
    }

    /// <summary>
    /// <c>AllowedApiOperations</c> route ŞABLONU verdiği için buradaki eşleşme tam olabilir:
    /// yazım hatası ya da yeniden adlandırılmış bir route, listeyi sessizce ölü bırakır.
    /// </summary>
    [Fact]
    public void Allow_Listed_Operations_Should_Match_A_Published_Route()
    {
        var options = new BranchBoxOptions();
        var routes = PublishedRoutes();

        var orphans = options.AllowedApiOperations
            .Where(operation => !routes.Any(route =>
                string.Equals(route.Template, operation.RouteTemplate.TrimStart('/'), StringComparison.OrdinalIgnoreCase) &&
                route.Methods.Contains(operation.Method, StringComparer.OrdinalIgnoreCase)))
            .Select(operation => $"{operation.Method} {operation.RouteTemplate}")
            .OrderBy(x => x, StringComparer.Ordinal)
            .ToList();

        orphans.ShouldBeEmpty(
            "Beyaz listedeki operasyon(lar) hiçbir route ile eşleşmiyor; liste bu satırlar için " +
            "ölü: " + string.Join(", ", orphans));
    }

    private IReadOnlyList<PublishedRoute> PublishedRoutes()
    {
        using var scope = ServiceProvider.CreateScope();

        var provider = scope.ServiceProvider
            .GetRequiredService<IActionDescriptorCollectionProvider>();

        return provider.ActionDescriptors.Items
            .Where(action => action.AttributeRouteInfo?.Template != null)
            .Select(action => new PublishedRoute(
                action.AttributeRouteInfo!.Template!,
                action.ActionConstraints?
                    .OfType<HttpMethodActionConstraint>()
                    .SelectMany(constraint => constraint.HttpMethods)
                    .Distinct()
                    .ToArray() ?? Array.Empty<string>()))
            .ToList();
    }

    /// <summary>
    /// Önek karşılaştırması SEGMENT sınırında yapılır: <c>api/products</c> öneki
    /// <c>api/products/categories</c>'i kapsar ama <c>api/products-archive</c>'ı kapsamaz.
    /// </summary>
    private static bool IsUnder(string template, string prefix)
    {
        return template.Equals(prefix, StringComparison.OrdinalIgnoreCase)
            || template.StartsWith(prefix + "/", StringComparison.OrdinalIgnoreCase);
    }

    private sealed record PublishedRoute(string Template, string[] Methods);
}
