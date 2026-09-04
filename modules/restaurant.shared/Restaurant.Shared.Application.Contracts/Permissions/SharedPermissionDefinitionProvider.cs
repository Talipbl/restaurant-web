using Restaurant.Shared.Localization;
using Volo.Abp.Authorization.Permissions;
using Volo.Abp.Localization;
using Volo.Abp.MultiTenancy;

namespace Restaurant.Shared.Permissions;

public class SharedPermissionDefinitionProvider : PermissionDefinitionProvider
{
    public override void Define(IPermissionDefinitionContext context)
    {
        var sharedGroup = context.AddGroup(SharedPermissions.GroupName, L("Permission:Shared"));

        var organizationUnitsPermission = sharedGroup.AddPermission(
            SharedPermissions.OrganizationUnits.Default,
            L("Permission:OrganizationUnits"));

        organizationUnitsPermission.AddChild(
            SharedPermissions.OrganizationUnits.View,
            L("Permission:OrganizationUnits.View"));

        organizationUnitsPermission.AddChild(
            SharedPermissions.OrganizationUnits.Create,
            L("Permission:OrganizationUnits.Create"));

        organizationUnitsPermission.AddChild(
            SharedPermissions.OrganizationUnits.Edit,
            L("Permission:OrganizationUnits.Edit"));

        organizationUnitsPermission.AddChild(
            SharedPermissions.OrganizationUnits.Delete,
            L("Permission:OrganizationUnits.Delete"));

        organizationUnitsPermission.AddChild(
            SharedPermissions.OrganizationUnits.ManageUsers,
            L("Permission:OrganizationUnits.ManageUsers"));

        organizationUnitsPermission.AddChild(
            SharedPermissions.OrganizationUnits.ViewAll,
            L("Permission:OrganizationUnits.ViewAll"));

        var businessDayPermission = sharedGroup.AddPermission(
            SharedPermissions.BusinessDay.Default,
            L("Permission:BusinessDay"));

        businessDayPermission.AddChild(
            SharedPermissions.BusinessDay.View,
            L("Permission:BusinessDay.View"));

        businessDayPermission.AddChild(
            SharedPermissions.BusinessDay.Open,
            L("Permission:BusinessDay.Open"));

        businessDayPermission.AddChild(
            SharedPermissions.BusinessDay.Close,
            L("Permission:BusinessDay.Close"));

        businessDayPermission.AddChild(
            SharedPermissions.BusinessDay.ManageSettings,
            L("Permission:BusinessDay.ManageSettings"));

        var cashSessionsPermission = sharedGroup.AddPermission(
            SharedPermissions.CashSessions.Default,
            L("Permission:CashSessions"));

        cashSessionsPermission.AddChild(
            SharedPermissions.CashSessions.View,
            L("Permission:CashSessions.View"));

        cashSessionsPermission.AddChild(
            SharedPermissions.CashSessions.Open,
            L("Permission:CashSessions.Open"));

        cashSessionsPermission.AddChild(
            SharedPermissions.CashSessions.Close,
            L("Permission:CashSessions.Close"));

        cashSessionsPermission.AddChild(
            SharedPermissions.CashSessions.RecordMovement,
            L("Permission:CashSessions.RecordMovement"));

        var dayEndReportsPermission = sharedGroup.AddPermission(
            SharedPermissions.DayEndReports.Default,
            L("Permission:DayEndReports"));

        dayEndReportsPermission.AddChild(
            SharedPermissions.DayEndReports.View,
            L("Permission:DayEndReports.View"));

        dayEndReportsPermission.AddChild(
            SharedPermissions.DayEndReports.Regenerate,
            L("Permission:DayEndReports.Regenerate"));

        var salesReportPermission = sharedGroup.AddPermission(
            SharedPermissions.SalesReport.Default,
            L("Permission:SalesReport"));

        salesReportPermission.AddChild(
            SharedPermissions.SalesReport.View,
            L("Permission:SalesReport.View"));

        salesReportPermission.AddChild(
            SharedPermissions.SalesReport.ViewDensity,
            L("Permission:SalesReport.ViewDensity"));

        var kitchenPerformancePermission = sharedGroup.AddPermission(
            SharedPermissions.KitchenPerformance.Default,
            L("Permission:KitchenPerformance"));

        kitchenPerformancePermission.AddChild(
            SharedPermissions.KitchenPerformance.View,
            L("Permission:KitchenPerformance.View"));

        var usersPermission = sharedGroup.AddPermission(
            SharedPermissions.Users.Default,
            L("Permission:Users"));

        usersPermission.AddChild(
            SharedPermissions.Users.ResetPassword,
            L("Permission:Users.ResetPassword"));

        var sessionLockPermission = sharedGroup.AddPermission(
            SharedPermissions.SessionLock.Default,
            L("Permission:SessionLock"));

        sessionLockPermission.AddChild(
            SharedPermissions.SessionLock.ManageSettings,
            L("Permission:SessionLock.ManageSettings"));

        sessionLockPermission.AddChild(
            SharedPermissions.SessionLock.ViewAuditLog,
            L("Permission:SessionLock.ViewAuditLog"));

       var tenantDomainsPermission = sharedGroup.AddPermission(
            SharedPermissions.TenantDomains.Default,
            L("Permission:TenantDomains"),
            MultiTenancySides.Host);

        tenantDomainsPermission.AddChild(
            SharedPermissions.TenantDomains.Create,
            L("Permission:TenantDomains.Create"),
            MultiTenancySides.Host);

        tenantDomainsPermission.AddChild(
            SharedPermissions.TenantDomains.Delete,
            L("Permission:TenantDomains.Delete"),
            MultiTenancySides.Host);

        DefineTenantProfilePermissions(sharedGroup);
    }
    private static void DefineTenantProfilePermissions(PermissionGroupDefinition sharedGroup)
    {
        // Kiracının KENDİ profili - host'un böyle bir profili yoktur, o yüzden Tenant tarafı.
        var tenantProfilesPermission = sharedGroup.AddPermission(
            SharedPermissions.TenantProfiles.Default,
            L("Permission:TenantProfiles"),
            MultiTenancySides.Tenant);

        tenantProfilesPermission.AddChild(
            SharedPermissions.TenantProfiles.Manage,
            L("Permission:TenantProfiles.Manage"),
            MultiTenancySides.Tenant);

        // bkz. REST-281 - kutu kayıt defteri. Kutu bir kiracının şubesinde çalışır, bu yüzden
        // izinler kiracı tarafındadır.
        var siteControllersPermission = sharedGroup.AddPermission(
            SharedPermissions.SiteControllers.Default,
            L("Permission:SiteControllers"),
            MultiTenancySides.Tenant);

        siteControllersPermission.AddChild(
            SharedPermissions.SiteControllers.Create,
            L("Permission:SiteControllers.Create"),
            MultiTenancySides.Tenant);

        siteControllersPermission.AddChild(
            SharedPermissions.SiteControllers.Update,
            L("Permission:SiteControllers.Update"),
            MultiTenancySides.Tenant);

        siteControllersPermission.AddChild(
            SharedPermissions.SiteControllers.ManageCredentials,
            L("Permission:SiteControllers.ManageCredentials"),
            MultiTenancySides.Tenant);

        siteControllersPermission.AddChild(
            SharedPermissions.SiteControllers.Revoke,
            L("Permission:SiteControllers.Revoke"),
            MultiTenancySides.Tenant);

        // Tüm kiracıların profillerini görmek yalnızca host'a ait bir yetkidir; bu izin bir
        // kiracıya verilebilseydi o kiracı diğerlerinin yetkili kişi bilgilerini okuyabilirdi.
        sharedGroup.AddPermission(
            SharedPermissions.TenantProfiles.ViewAll,
            L("Permission:TenantProfiles.ViewAll"),
            MultiTenancySides.Host);
    }

    private static LocalizableString L(string name)
    {
        return LocalizableString.Create<SharedResource>(name);
    }
}
