using Volo.Abp.Authorization.Permissions;

namespace Restaurant.Shared.Permissions;

public class SharedPermissionDefinitionProvider : PermissionDefinitionProvider
{
    public override void Define(IPermissionDefinitionContext context)
    {
        var myGroup = context.AddGroup(SharedPermissions.GroupName);
    }
}
