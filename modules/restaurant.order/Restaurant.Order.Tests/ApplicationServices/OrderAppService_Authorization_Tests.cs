using System.Reflection;
using Microsoft.AspNetCore.Authorization;
using Restaurant.Order.Services;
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
    [Theory]
    [InlineData(nameof(OrderAppService.GetAsync), OrderPermissions.Orders.View)]
    [InlineData(nameof(OrderAppService.GetListAsync), OrderPermissions.Orders.View)]
    [InlineData(nameof(OrderAppService.CreateAsync), OrderPermissions.Orders.Create)]
    [InlineData(nameof(OrderAppService.AddLineAsync), OrderPermissions.Orders.AddLine)]
    [InlineData(nameof(OrderAppService.RemoveLineAsync), OrderPermissions.Orders.RemoveLine)]
    [InlineData(nameof(OrderAppService.CloseAsync), OrderPermissions.Orders.Close)]
    [InlineData(nameof(OrderAppService.CancelAsync), OrderPermissions.Orders.Cancel)]
    // bkz. REST-221
    [InlineData(nameof(OrderAppService.GetOrderReportListAsync), OrderPermissions.Orders.ViewOrderReport)]
    [InlineData(nameof(OrderAppService.GetReportDetailAsync), OrderPermissions.Orders.ViewOrderReport)]
    [InlineData(nameof(OrderAppService.GetOpenOrdersAsync), OrderPermissions.Orders.ViewOrderReport)]
    [InlineData(nameof(OrderAppService.ExportOrderReportAsync), OrderPermissions.Orders.ViewOrderReport)]
    // bkz. REST-228
    [InlineData(nameof(OrderAppService.GetCampaignUsageReportAsync), OrderPermissions.Orders.ViewCampaignUsageReport)]
    [InlineData(nameof(OrderAppService.ExportCampaignUsageReportAsync), OrderPermissions.Orders.ViewCampaignUsageReport)]
    // bkz. REST-225
    [InlineData(nameof(OrderAppService.GetVoidCompWasteReportAsync), OrderPermissions.Orders.ViewVoidCompWasteReport)]
    [InlineData(nameof(OrderAppService.ExportVoidCompWasteReportAsync), OrderPermissions.Orders.ViewVoidCompWasteReport)]
    // bkz. REST-226
    [InlineData(nameof(OrderAppService.GetTableTurnoverReportAsync), OrderPermissions.Orders.ViewTableTurnoverReport)]
    [InlineData(nameof(OrderAppService.ExportTableTurnoverReportAsync), OrderPermissions.Orders.ViewTableTurnoverReport)]
    // bkz. REST-227
    [InlineData(nameof(OrderAppService.GetTipReportAsync), OrderPermissions.Orders.ViewTipReport)]
    [InlineData(nameof(OrderAppService.ExportTipReportAsync), OrderPermissions.Orders.ViewTipReport)]
    // bkz. REST-223
    [InlineData(nameof(OrderAppService.GetStaffPerformanceReportAsync), OrderPermissions.Orders.ViewStaffPerformanceReport)]
    [InlineData(nameof(OrderAppService.ExportStaffPerformanceReportAsync), OrderPermissions.Orders.ViewStaffPerformanceReport)]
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
