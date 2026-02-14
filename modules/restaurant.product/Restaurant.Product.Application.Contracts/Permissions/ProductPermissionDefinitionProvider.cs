using Volo.Abp.Authorization.Permissions;

namespace Restaurant.Product.Permissions;

public class ProductPermissionDefinitionProvider : PermissionDefinitionProvider
{
    public override void Define(IPermissionDefinitionContext context)
    {
        var myGroup = context.AddGroup(ProductPermissions.GroupName);
    }
}
