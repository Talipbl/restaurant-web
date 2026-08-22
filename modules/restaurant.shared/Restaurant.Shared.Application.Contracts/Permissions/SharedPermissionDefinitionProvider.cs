using Restaurant.Shared.Localization;
using Volo.Abp.Authorization.Permissions;
using Volo.Abp.Localization;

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
    }
    private static LocalizableString L(string name)
    {
        return LocalizableString.Create<SharedResource>(name);
    }
}
