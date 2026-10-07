using System.Reflection;
using System.Linq;
using Microsoft.AspNetCore.Authorization;
using Restaurant.Order.Services;
using Restaurant.Shared.Sync;
using Shouldly;
using Xunit;

namespace Restaurant.Order.Tests.ApplicationServices;

/// <summary>
/// OrderPermissions.Orders içinde View/Create/AddLine/RemoveLine izinleri tanımlı; bunlara
/// karşılık gelen OrderAppService metotlarının [Authorize] attribute'una sahip olduğunu doğrular
/// (bkz. Inventory_Authorization_Tests - aynı desen).
/// </summary>
public class OrderAppService_Authorization_Tests
{
    [Fact]
    public void Every_Order_Mutation_Should_Declare_Write_Authority_Guard()
    {
        var unguardedMethods = typeof(OrderAppService)
            .GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.DeclaredOnly)
            .Where(method => !method.Name.StartsWith("Get") && method.Name != nameof(OrderAppService.CreateAsync))
            .Where(method => method.GetCustomAttribute<OrderWriteGuardedAttribute>() == null)
            .Select(method => method.Name)
            .ToArray();

        unguardedMethods.ShouldBeEmpty(
            "Yeni Order mutasyonları sahiplik guard'ını açıkça bildirmelidir.");
    }

    [Fact]
    public void Every_Offline_Order_Mutation_Should_Declare_Sync_Command()
    {
        var missingMethods = typeof(OrderAppService)
            .GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.DeclaredOnly)
            .Where(method => !method.Name.StartsWith("Get"))
            // Sahiplik devri bulut yönetim işlemidir; BranchBox satış yüzeyinden yayınlanmaz.
            .Where(method => method.Name != nameof(OrderAppService.TransferOwnershipAsync))
            .Where(method => method.GetCustomAttribute<SyncCommandAttribute>() == null)
            .Select(method => method.Name)
            .ToArray();

        missingMethods.ShouldBeEmpty(
            "Yeni offline sipariş mutasyonları sürümlü SyncCommand sözleşmesini açıkça bildirmelidir.");
    }

    [Theory]
    [InlineData(nameof(OrderAppService.GetAsync), OrderPermissions.Orders.View)]
    [InlineData(nameof(OrderAppService.GetListAsync), OrderPermissions.Orders.View)]
    [InlineData(nameof(OrderAppService.CreateAsync), OrderPermissions.Orders.Create)]
    [InlineData(nameof(OrderAppService.AddLineAsync), OrderPermissions.Orders.AddLine)]
    [InlineData(nameof(OrderAppService.RemoveLineAsync), OrderPermissions.Orders.RemoveLine)]
    [InlineData(nameof(OrderAppService.CloseAsync), OrderPermissions.Orders.Close)]
    [InlineData(nameof(OrderAppService.CancelAsync), OrderPermissions.Orders.Cancel)]
    [InlineData(nameof(OrderAppService.TransferOwnershipAsync), OrderPermissions.Orders.TransferOwnership)]
    // GetOpenOrderCountAsync de korunur; yoksa OrderController'ın open-count ucu izinsiz kalırdı.
    [InlineData(nameof(OrderAppService.GetOpenOrderCountAsync), OrderPermissions.Orders.View)]
    public void OrderAppService_Method_Should_Require_Authorization(string methodName, string expectedPolicy)
    {
        var method = typeof(OrderAppService).GetMethod(methodName);
        method.ShouldNotBeNull($"OrderAppService.{methodName} bulunamadı.");

        var authorizeAttribute = method!.GetCustomAttribute<AuthorizeAttribute>();

        authorizeAttribute.ShouldNotBeNull(
            $"OrderAppService.{methodName} bir [Authorize] attribute'una sahip değil. Beklenen policy: '{expectedPolicy}'.");

        authorizeAttribute!.Policy.ShouldBe(
            expectedPolicy,
            $"OrderAppService.{methodName} '{authorizeAttribute.Policy}' policy'sini kullanıyor, beklenen '{expectedPolicy}'.");
    }
}

/// <summary>OrderReportAppService'teki raporlama metotlarının [Authorize] denetimi.</summary>
public class OrderReportAppService_Authorization_Tests
{
    [Theory]
    // bkz. REST-185
    [InlineData(nameof(OrderReportAppService.GetDiscountMarginReportAsync), OrderPermissions.Orders.ViewDiscountMarginReport)]
    // bkz. REST-221
    [InlineData(nameof(OrderReportAppService.GetOrderReportListAsync), OrderPermissions.Orders.ViewOrderReport)]
    [InlineData(nameof(OrderReportAppService.GetReportDetailAsync), OrderPermissions.Orders.ViewOrderReport)]
    [InlineData(nameof(OrderReportAppService.GetOpenOrdersAsync), OrderPermissions.Orders.ViewOrderReport)]
    [InlineData(nameof(OrderReportAppService.ExportOrderReportAsync), OrderPermissions.Orders.ViewOrderReport)]
    // Bu 4 metot cross-module ham veri kaynağıdır; [Authorize] eksik olursa OrderReportController
    // üzerinden HTTP'den izin kontrolü olmadan erişilir.
    [InlineData(nameof(OrderReportAppService.GetBusinessDaySalesSummaryAsync), OrderPermissions.Orders.ViewOrderReport)]
    [InlineData(nameof(OrderReportAppService.GetBusinessDayLineSalesAsync), OrderPermissions.Orders.ViewOrderReport)]
    [InlineData(nameof(OrderReportAppService.GetHourlyDensityFactsAsync), OrderPermissions.Orders.ViewOrderReport)]
    [InlineData(nameof(OrderReportAppService.GetKitchenPerformanceFactsAsync), OrderPermissions.Orders.ViewOrderReport)]
    // bkz. REST-228
    [InlineData(nameof(OrderReportAppService.GetCampaignUsageReportAsync), OrderPermissions.Orders.ViewCampaignUsageReport)]
    [InlineData(nameof(OrderReportAppService.ExportCampaignUsageReportAsync), OrderPermissions.Orders.ViewCampaignUsageReport)]
    // bkz. REST-225
    [InlineData(nameof(OrderReportAppService.GetVoidCompWasteReportAsync), OrderPermissions.Orders.ViewVoidCompWasteReport)]
    [InlineData(nameof(OrderReportAppService.ExportVoidCompWasteReportAsync), OrderPermissions.Orders.ViewVoidCompWasteReport)]
    // bkz. REST-226
    [InlineData(nameof(OrderReportAppService.GetTableTurnoverReportAsync), OrderPermissions.Orders.ViewTableTurnoverReport)]
    [InlineData(nameof(OrderReportAppService.ExportTableTurnoverReportAsync), OrderPermissions.Orders.ViewTableTurnoverReport)]
    // bkz. REST-227
    [InlineData(nameof(OrderReportAppService.GetTipReportAsync), OrderPermissions.Orders.ViewTipReport)]
    [InlineData(nameof(OrderReportAppService.ExportTipReportAsync), OrderPermissions.Orders.ViewTipReport)]
    // bkz. REST-223
    [InlineData(nameof(OrderReportAppService.GetStaffPerformanceReportAsync), OrderPermissions.Orders.ViewStaffPerformanceReport)]
    [InlineData(nameof(OrderReportAppService.ExportStaffPerformanceReportAsync), OrderPermissions.Orders.ViewStaffPerformanceReport)]
    public void OrderReportAppService_Method_Should_Require_Authorization(string methodName, string expectedPolicy)
    {
        var method = typeof(OrderReportAppService).GetMethod(methodName);
        method.ShouldNotBeNull($"OrderReportAppService.{methodName} bulunamadı.");

        var authorizeAttribute = method!.GetCustomAttribute<AuthorizeAttribute>();

        authorizeAttribute.ShouldNotBeNull(
            $"OrderReportAppService.{methodName} bir [Authorize] attribute'una sahip değil. Beklenen policy: '{expectedPolicy}'.");

        authorizeAttribute!.Policy.ShouldBe(
            expectedPolicy,
            $"OrderReportAppService.{methodName} '{authorizeAttribute.Policy}' policy'sini kullanıyor, beklenen '{expectedPolicy}'.");
    }
}
