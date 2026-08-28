using System.Reflection;
using Microsoft.AspNetCore.Authorization;
using Restaurant.Shared.Organizations;
using Restaurant.Shared.Permissions;
using Restaurant.Shared.Samples;
using Restaurant.Shared.Security;
using Shouldly;
using Xunit;

namespace Restaurant.Shared.Tests.ApplicationServices;

/// <summary>
/// Organizasyon birimi yönetimi ve üye verileri, ilgili izinler olmadan erişilemez olmalıdır.
/// </summary>
public class OrganizationUnitAppService_Authorization_Tests
{
    [Theory]
    [InlineData(nameof(OrganizationUnitAppService.GetAsync), SharedPermissions.OrganizationUnits.View)]
    [InlineData(nameof(OrganizationUnitAppService.GetListAsync), SharedPermissions.OrganizationUnits.View)]
    [InlineData(nameof(OrganizationUnitAppService.GetChildrenAsync), SharedPermissions.OrganizationUnits.View)]
    [InlineData(nameof(OrganizationUnitAppService.GetRootListAsync), SharedPermissions.OrganizationUnits.View)]
    [InlineData(nameof(OrganizationUnitAppService.GetUsersAsync), SharedPermissions.OrganizationUnits.ManageUsers)]
    [InlineData(nameof(OrganizationUnitAppService.GetAvailableUsersAsync), SharedPermissions.OrganizationUnits.ManageUsers)]
    public void OrganizationUnitAppService_Read_Method_Should_Require_Authorization(string methodName, string expectedPolicy)
    {
        AssertMethodPolicy(methodName, expectedPolicy);
    }

    [Theory]
    [InlineData(nameof(OrganizationUnitAppService.CreateAsync), SharedPermissions.OrganizationUnits.Create)]
    [InlineData(nameof(OrganizationUnitAppService.UpdateAsync), SharedPermissions.OrganizationUnits.Edit)]
    [InlineData(nameof(OrganizationUnitAppService.DeleteAsync), SharedPermissions.OrganizationUnits.Delete)]
    [InlineData(nameof(OrganizationUnitAppService.MoveAsync), SharedPermissions.OrganizationUnits.Edit)]
    [InlineData(nameof(OrganizationUnitAppService.AddUserAsync), SharedPermissions.OrganizationUnits.ManageUsers)]
    [InlineData(nameof(OrganizationUnitAppService.RemoveUserAsync), SharedPermissions.OrganizationUnits.ManageUsers)]
    public void OrganizationUnitAppService_Mutating_Method_Should_Require_Authorization(string methodName, string expectedPolicy)
    {
        AssertMethodPolicy(methodName, expectedPolicy);
    }

    private static void AssertMethodPolicy(string methodName, string expectedPolicy)
    {
        var method = typeof(OrganizationUnitAppService).GetMethod(methodName);
        method.ShouldNotBeNull($"OrganizationUnitAppService.{methodName} bulunamadı.");

        var authorizeAttribute = method!.GetCustomAttribute<AuthorizeAttribute>();

        authorizeAttribute.ShouldNotBeNull(
            $"OrganizationUnitAppService.{methodName} bir [Authorize] attribute'una sahip değil. Beklenen policy: '{expectedPolicy}'.");

        authorizeAttribute!.Policy.ShouldBe(
            expectedPolicy,
            $"OrganizationUnitAppService.{methodName} '{authorizeAttribute.Policy}' policy'sini kullanıyor, beklenen '{expectedPolicy}'.");
    }
}

/// <summary>bkz. REST-215 - iş günü açma/kapama ve ayarları, ilgili izinler olmadan erişilemez olmalıdır.</summary>
public class BusinessDayAppService_Authorization_Tests
{
    [Theory]
    [InlineData(nameof(BusinessDayAppService.GetCurrentAsync), SharedPermissions.BusinessDay.View)]
    [InlineData(nameof(BusinessDayAppService.GetListAsync), SharedPermissions.BusinessDay.View)]
    [InlineData(nameof(BusinessDayAppService.OpenAsync), SharedPermissions.BusinessDay.Open)]
    [InlineData(nameof(BusinessDayAppService.CloseAsync), SharedPermissions.BusinessDay.Close)]
    [InlineData(nameof(BusinessDayAppService.GetSettingsAsync), SharedPermissions.BusinessDay.ManageSettings)]
    [InlineData(nameof(BusinessDayAppService.UpdateSettingsAsync), SharedPermissions.BusinessDay.ManageSettings)]
    public void BusinessDayAppService_Method_Should_Require_Authorization(string methodName, string expectedPolicy)
    {
        var method = typeof(BusinessDayAppService).GetMethod(methodName);
        method.ShouldNotBeNull($"BusinessDayAppService.{methodName} bulunamadı.");

        var authorizeAttribute = method!.GetCustomAttribute<AuthorizeAttribute>();

        authorizeAttribute.ShouldNotBeNull(
            $"BusinessDayAppService.{methodName} bir [Authorize] attribute'una sahip değil. Beklenen policy: '{expectedPolicy}'.");

        authorizeAttribute!.Policy.ShouldBe(
            expectedPolicy,
            $"BusinessDayAppService.{methodName} '{authorizeAttribute.Policy}' policy'sini kullanıyor, beklenen '{expectedPolicy}'.");
    }
}

/// <summary>bkz. REST-216 - kasa oturumu açma/kapama/hareket kaydı, ilgili izinler olmadan erişilemez olmalıdır.</summary>
public class CashSessionAppService_Authorization_Tests
{
    [Theory]
    [InlineData(nameof(CashSessionAppService.GetCurrentAsync), SharedPermissions.CashSessions.View)]
    [InlineData(nameof(CashSessionAppService.GetOpenForCurrentOrganizationUnitAsync), SharedPermissions.CashSessions.View)]
    [InlineData(nameof(CashSessionAppService.GetAsync), SharedPermissions.CashSessions.View)]
    [InlineData(nameof(CashSessionAppService.GetMovementsAsync), SharedPermissions.CashSessions.View)]
    [InlineData(nameof(CashSessionAppService.OpenAsync), SharedPermissions.CashSessions.Open)]
    [InlineData(nameof(CashSessionAppService.CloseAsync), SharedPermissions.CashSessions.Close)]
    [InlineData(nameof(CashSessionAppService.AddMovementAsync), SharedPermissions.CashSessions.RecordMovement)]
    // bkz. REST-220
    [InlineData(nameof(CashSessionAppService.GetSessionReportAsync), SharedPermissions.CashSessions.View)]
    [InlineData(nameof(CashSessionAppService.GetCashierComparisonAsync), SharedPermissions.CashSessions.View)]
    [InlineData(nameof(CashSessionAppService.ExportSessionReportAsync), SharedPermissions.CashSessions.View)]
    public void CashSessionAppService_Method_Should_Require_Authorization(string methodName, string expectedPolicy)
    {
        var method = typeof(CashSessionAppService).GetMethod(methodName);
        method.ShouldNotBeNull($"CashSessionAppService.{methodName} bulunamadı.");

        var authorizeAttribute = method!.GetCustomAttribute<AuthorizeAttribute>();

        authorizeAttribute.ShouldNotBeNull(
            $"CashSessionAppService.{methodName} bir [Authorize] attribute'una sahip değil. Beklenen policy: '{expectedPolicy}'.");

        authorizeAttribute!.Policy.ShouldBe(
            expectedPolicy,
            $"CashSessionAppService.{methodName} '{authorizeAttribute.Policy}' policy'sini kullanıyor, beklenen '{expectedPolicy}'.");
    }
}

/// <summary>bkz. REST-219 - gün sonu (Z) raporu görüntüleme/yeniden hesaplama, ilgili izinler olmadan erişilemez olmalıdır.</summary>
public class DayEndReportAppService_Authorization_Tests
{
    [Theory]
    [InlineData(nameof(DayEndReportAppService.GetAsync), SharedPermissions.DayEndReports.View)]
    [InlineData(nameof(DayEndReportAppService.GetListAsync), SharedPermissions.DayEndReports.View)]
    [InlineData(nameof(DayEndReportAppService.RegenerateAsync), SharedPermissions.DayEndReports.Regenerate)]
    [InlineData(nameof(DayEndReportAppService.ExportAsync), SharedPermissions.DayEndReports.View)]
    public void DayEndReportAppService_Method_Should_Require_Authorization(string methodName, string expectedPolicy)
    {
        var method = typeof(DayEndReportAppService).GetMethod(methodName);
        method.ShouldNotBeNull($"DayEndReportAppService.{methodName} bulunamadı.");

        var authorizeAttribute = method!.GetCustomAttribute<AuthorizeAttribute>();

        authorizeAttribute.ShouldNotBeNull(
            $"DayEndReportAppService.{methodName} bir [Authorize] attribute'una sahip değil. Beklenen policy: '{expectedPolicy}'.");

        authorizeAttribute!.Policy.ShouldBe(
            expectedPolicy,
            $"DayEndReportAppService.{methodName} '{authorizeAttribute.Policy}' policy'sini kullanıyor, beklenen '{expectedPolicy}'.");
    }
}

/// <summary>bkz. REST-222 - günlük satış raporu, ilgili izin olmadan erişilemez olmalıdır.</summary>
public class SalesReportAppService_Authorization_Tests
{
    [Theory]
    [InlineData(nameof(SalesReportAppService.GetAsync), SharedPermissions.SalesReport.View)]
    [InlineData(nameof(SalesReportAppService.GetComboComponentBreakdownAsync), SharedPermissions.SalesReport.View)]
    [InlineData(nameof(SalesReportAppService.ExportAsync), SharedPermissions.SalesReport.View)]
    // bkz. REST-224
    [InlineData(nameof(SalesReportAppService.GetHourlyDensityReportAsync), SharedPermissions.SalesReport.ViewDensity)]
    [InlineData(nameof(SalesReportAppService.ExportHourlyDensityReportAsync), SharedPermissions.SalesReport.ViewDensity)]
    public void SalesReportAppService_Method_Should_Require_Authorization(string methodName, string expectedPolicy)
    {
        var method = typeof(SalesReportAppService).GetMethod(methodName);
        method.ShouldNotBeNull($"SalesReportAppService.{methodName} bulunamadı.");

        var authorizeAttribute = method!.GetCustomAttribute<AuthorizeAttribute>();

        authorizeAttribute.ShouldNotBeNull(
            $"SalesReportAppService.{methodName} bir [Authorize] attribute'una sahip değil. Beklenen policy: '{expectedPolicy}'.");

        authorizeAttribute!.Policy.ShouldBe(
            expectedPolicy,
            $"SalesReportAppService.{methodName} '{authorizeAttribute.Policy}' policy'sini kullanıyor, beklenen '{expectedPolicy}'.");
    }
}

/// <summary>bkz. REST-229</summary>
public class KitchenPerformanceAppService_Authorization_Tests
{
    [Theory]
    [InlineData(nameof(KitchenPerformanceAppService.GetAsync), SharedPermissions.KitchenPerformance.View)]
    [InlineData(nameof(KitchenPerformanceAppService.ExportAsync), SharedPermissions.KitchenPerformance.View)]
    public void KitchenPerformanceAppService_Method_Should_Require_Authorization(string methodName, string expectedPolicy)
    {
        var method = typeof(KitchenPerformanceAppService).GetMethod(methodName);
        method.ShouldNotBeNull($"KitchenPerformanceAppService.{methodName} bulunamadı.");

        var authorizeAttribute = method!.GetCustomAttribute<AuthorizeAttribute>();

        authorizeAttribute.ShouldNotBeNull(
            $"KitchenPerformanceAppService.{methodName} bir [Authorize] attribute'una sahip değil. Beklenen policy: '{expectedPolicy}'.");

        authorizeAttribute!.Policy.ShouldBe(
            expectedPolicy,
            $"KitchenPerformanceAppService.{methodName} '{authorizeAttribute.Policy}' policy'sini kullanıyor, beklenen '{expectedPolicy}'.");
    }
}

/// <summary>bkz. REST-232 - UpdateSettingsAsync izin ister; GetSettingsAsync BİLİNÇLİ olarak izin GEREKTİRMEZ (her oturum açmış kullanıcı kendi şubesinin kilit süresini bilmeli).</summary>
public class BranchSecuritySettingsAppService_Authorization_Tests
{
    [Fact]
    public void UpdateSettingsAsync_Should_Require_ManageSettings_Permission()
    {
        var method = typeof(BranchSecuritySettingsAppService).GetMethod(nameof(BranchSecuritySettingsAppService.UpdateSettingsAsync));
        method.ShouldNotBeNull();

        var authorizeAttribute = method!.GetCustomAttribute<AuthorizeAttribute>();

        authorizeAttribute.ShouldNotBeNull();
        authorizeAttribute!.Policy.ShouldBe(SharedPermissions.SessionLock.ManageSettings);
    }

    [Fact]
    public void GetSettingsAsync_Should_Not_Require_A_Specific_Permission()
    {
        var method = typeof(BranchSecuritySettingsAppService).GetMethod(nameof(BranchSecuritySettingsAppService.GetSettingsAsync));
        method.ShouldNotBeNull();

        method!.GetCustomAttribute<AuthorizeAttribute>().ShouldBeNull(
            "GetSettingsAsync herhangi bir oturum açmış kullanıcı için erişilebilir olmalı - frontend'in otomatik kilit zamanlayıcısı için.");
    }
}

/// <summary>bkz. REST-234 - kilit denetim kaydı sorgusu ilgili izin olmadan erişilemez olmalıdır.</summary>
public class SessionLockAuditLogAppService_Authorization_Tests
{
    [Fact]
    public void GetListAsync_Should_Require_ViewAuditLog_Permission()
    {
        var method = typeof(SessionLockAuditLogAppService).GetMethod(nameof(SessionLockAuditLogAppService.GetListAsync));
        method.ShouldNotBeNull();

        var authorizeAttribute = method!.GetCustomAttribute<AuthorizeAttribute>();

        authorizeAttribute.ShouldNotBeNull();
        authorizeAttribute!.Policy.ShouldBe(SharedPermissions.SessionLock.ViewAuditLog);
    }
}

/// <summary>
/// Başka bir kullanıcının parolasını sıfırlama, ABP'nin AbpIdentity.Users.Update izninden AYRI
/// olan Shared.Users.ResetPassword izni olmadan erişilemez olmalıdır.
/// </summary>
public class UserPasswordAdminAppService_Authorization_Tests
{
    [Fact]
    public void ResetPasswordAsync_Should_Require_Authorization()
    {
        var method = typeof(UserPasswordAdminAppService).GetMethod(
            nameof(UserPasswordAdminAppService.ResetPasswordAsync));
        method.ShouldNotBeNull("UserPasswordAdminAppService.ResetPasswordAsync bulunamadı.");

        var authorizeAttribute = method!.GetCustomAttribute<AuthorizeAttribute>();

        authorizeAttribute.ShouldNotBeNull(
            "UserPasswordAdminAppService.ResetPasswordAsync bir [Authorize] attribute'una sahip değil.");

        authorizeAttribute!.Policy.ShouldBe(SharedPermissions.Users.ResetPassword);
    }
}
