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
    // bkz. REST-264 - GetOpenOrderCountAsync'in önceden [Authorize] YOKTU (OrderController'ın
    // open-count endpoint'i de korumasızdı); OrderOpenOrderCountProvider'a delege edilirken eklendi.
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

/// <summary>bkz. REST-215 sonrası refactor - REST-219→229 arasında IOrderAppService'e biriken raporlama uç noktaları OrderReportAppService'e taşındı; bu sınıf o taşınan metotların [Authorize] denetimini üstlenir.</summary>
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
    // bkz. REST-219/222/224/229 + REST-263 - bu 4 metodun ["cross-module ham veri kaynağı"]
    // [Authorize] EKSİĞİ canlıda doğrulanan gerçek bir yetkilendirme açığıydı (OrderReportController
    // üzerinden HTTP'den hiçbir izin kontrolü olmadan erişilebiliyordu) - bu regresyon testi olmasaydı sessizce tekrar açılabilirdi.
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
