using Restaurant.Devices.Localization;
using Volo.Abp.Authorization.Permissions;
using Volo.Abp.Localization;
using Volo.Abp.MultiTenancy;

namespace Restaurant.Devices.Permissions;

public class DevicesPermissionDefinitionProvider : PermissionDefinitionProvider
{
    public override void Define(IPermissionDefinitionContext context)
    {
        var devicesGroup = context.AddGroup(DevicesPermissions.GroupName, L("Permission:Devices"));

        // bkz. REST-281 - kutu bir kiracının şubesinde çalışır, bu yüzden izinler kiracı tarafındadır.
        var branchBoxes = devicesGroup.AddPermission(
            DevicesPermissions.BranchBoxes.Default,
            L("Permission:BranchBoxes"),
            MultiTenancySides.Tenant);

        branchBoxes.AddChild(
            DevicesPermissions.BranchBoxes.Create,
            L("Permission:BranchBoxes.Create"),
            MultiTenancySides.Tenant);

        branchBoxes.AddChild(
            DevicesPermissions.BranchBoxes.Update,
            L("Permission:BranchBoxes.Update"),
            MultiTenancySides.Tenant);

        branchBoxes.AddChild(
            DevicesPermissions.BranchBoxes.ManageCredentials,
            L("Permission:BranchBoxes.ManageCredentials"),
            MultiTenancySides.Tenant);

        branchBoxes.AddChild(
            DevicesPermissions.BranchBoxes.Revoke,
            L("Permission:BranchBoxes.Revoke"),
            MultiTenancySides.Tenant);

        branchBoxes.AddChild(
            DevicesPermissions.BranchBoxes.Activate,
            L("Permission:BranchBoxes.Activate"),
            MultiTenancySides.Tenant);
    }

    private static LocalizableString L(string name)
    {
        return LocalizableString.Create<DevicesResource>(name);
    }
}
