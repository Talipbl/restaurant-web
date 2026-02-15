using Volo.Abp.Authorization.Permissions;

namespace Restaurant.Recipe.Permissions;

public class RecipePermissionDefinitionProvider : PermissionDefinitionProvider
{
    public override void Define(IPermissionDefinitionContext context)
    {
        var myGroup = context.AddGroup(RecipePermissions.GroupName);
    }
}
