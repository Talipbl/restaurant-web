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

        DefineTenantPermissions(devicesGroup);
        DefineHostPermissions(devicesGroup);
    }

    /// <summary>
    /// bkz. REST-322 - kiracı kendi kutusunu GÖRÜR ve şubesi için geçiş onayı VERİR. Kurulum,
    /// provizyon ve geçişin yürütülmesi burada YOKTUR; onlar host tarafındadır.
    /// </summary>
    private static void DefineTenantPermissions(PermissionGroupDefinition devicesGroup)
    {
        // bkz. REST-281 - kutu bir kiracının şubesinde çalışır, bu yüzden görünürlük kiracıdadır.
        var branchBoxes = devicesGroup.AddPermission(
            DevicesPermissions.BranchBoxes.Default,
            L("Permission:BranchBoxes"),
            MultiTenancySides.Tenant);

        branchBoxes.AddChild(
            DevicesPermissions.BranchBoxes.ApproveCutover,
            L("Permission:BranchBoxes.ApproveCutover"),
            MultiTenancySides.Tenant);

        branchBoxes.AddChild(
            DevicesPermissions.BranchBoxes.RevokeCutoverApproval,
            L("Permission:BranchBoxes.RevokeCutoverApproval"),
            MultiTenancySides.Tenant);

        branchBoxes.AddChild(
            DevicesPermissions.BranchBoxes.AbortCutover,
            L("Permission:BranchBoxes.AbortCutover"),
            MultiTenancySides.Tenant);
    }

    /// <summary>
    /// bkz. REST-322 - host tarafı. <c>MultiTenancySides.Host</c> olmasının pratik sonucu:
    /// bu izinler kiracı rollerine <b>hiç verilemez</b>, yani kiracı kendi dükkânını habersiz
    /// kapatamaz ve host'un yürütme yetkisi kiracı tarafına sızmaz.
    /// </summary>
    private static void DefineHostPermissions(PermissionGroupDefinition devicesGroup)
    {
        var hostBranchBoxes = devicesGroup.AddPermission(
            DevicesPermissions.HostBranchBoxes.Default,
            L("Permission:Host.BranchBoxes"),
            MultiTenancySides.Host);

        hostBranchBoxes.AddChild(
            DevicesPermissions.HostBranchBoxes.Create,
            L("Permission:Host.BranchBoxes.Create"),
            MultiTenancySides.Host);

        hostBranchBoxes.AddChild(
            DevicesPermissions.HostBranchBoxes.Update,
            L("Permission:Host.BranchBoxes.Update"),
            MultiTenancySides.Host);

        hostBranchBoxes.AddChild(
            DevicesPermissions.HostBranchBoxes.ManageCredentials,
            L("Permission:Host.BranchBoxes.ManageCredentials"),
            MultiTenancySides.Host);

        hostBranchBoxes.AddChild(
            DevicesPermissions.HostBranchBoxes.Prepare,
            L("Permission:Host.BranchBoxes.Prepare"),
            MultiTenancySides.Host);

        hostBranchBoxes.AddChild(
            DevicesPermissions.HostBranchBoxes.Activate,
            L("Permission:Host.BranchBoxes.Activate"),
            MultiTenancySides.Host);

        hostBranchBoxes.AddChild(
            DevicesPermissions.HostBranchBoxes.Revoke,
            L("Permission:Host.BranchBoxes.Revoke"),
            MultiTenancySides.Host);

        hostBranchBoxes.AddChild(
            DevicesPermissions.HostBranchBoxes.EmergencyRevoke,
            L("Permission:Host.BranchBoxes.EmergencyRevoke"),
            MultiTenancySides.Host);

        hostBranchBoxes.AddChild(
            DevicesPermissions.HostBranchBoxes.CompleteRecovery,
            L("Permission:Host.BranchBoxes.CompleteRecovery"),
            MultiTenancySides.Host);

        hostBranchBoxes.AddChild(
            DevicesPermissions.HostBranchBoxes.AbortCutover,
            L("Permission:Host.BranchBoxes.AbortCutover"),
            MultiTenancySides.Host);

        // bkz. REST-331 - filo yazılım rollout'u. Kutu yönetiminden ayrı bir kök: sürüm dağıtmak
        // bütün filoyu etkiler, tek kutuyu kurmakla aynı ağırlıkta değil.
        var rollouts = devicesGroup.AddPermission(
            DevicesPermissions.HostBranchBoxRollouts.Default,
            L("Permission:Host.BranchBoxRollouts"),
            MultiTenancySides.Host);

        rollouts.AddChild(
            DevicesPermissions.HostBranchBoxRollouts.ManageReleases,
            L("Permission:Host.BranchBoxRollouts.ManageReleases"),
            MultiTenancySides.Host);

        rollouts.AddChild(
            DevicesPermissions.HostBranchBoxRollouts.ManagePlans,
            L("Permission:Host.BranchBoxRollouts.ManagePlans"),
            MultiTenancySides.Host);

        rollouts.AddChild(
            DevicesPermissions.HostBranchBoxRollouts.AssignBoxes,
            L("Permission:Host.BranchBoxRollouts.AssignBoxes"),
            MultiTenancySides.Host);
    }

    private static LocalizableString L(string name)
    {
        return LocalizableString.Create<DevicesResource>(name);
    }
}
