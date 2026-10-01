using Restaurant.Web.Localization;
using Volo.Abp.Authorization.Permissions;
using Volo.Abp.Localization;
using Volo.Abp.MultiTenancy;

namespace Restaurant.Web.Permissions;

public class WebPermissionDefinitionProvider : PermissionDefinitionProvider
{
    public override void Define(IPermissionDefinitionContext context)
    {
        var myGroup = context.AddGroup(WebPermissions.GroupName);

        // bkz. WebPermissions.TenantQuotas - MultiTenancySides.Host, izni kiracı rollerinde HİÇ
        // görünmez kılar (SharedPermissions.TenantDomains İLE AYNI gerekçe/desen).
        myGroup.AddPermission(
            WebPermissions.TenantQuotas.Default,
            L("Permission:TenantQuotas"),
            MultiTenancySides.Host);

        // bkz. REST-268 - TenantQuotas İLE AYNI gerekçe/desen.
        myGroup.AddPermission(
            WebPermissions.Tenants.ManageInvite,
            L("Permission:Tenants.ManageInvite"),
            MultiTenancySides.Host);
    }

    private static LocalizableString L(string name)
    {
        return LocalizableString.Create<WebResource>(name);
    }
}
