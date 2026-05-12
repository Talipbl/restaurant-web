using Volo.Abp.Authorization.Permissions;
using Volo.Abp.Localization;
using Restaurant.Inventory.Localization;

namespace Restaurant.Inventory.Permissions;

public class InventoryPermissionDefinitionProvider : PermissionDefinitionProvider
{
    public override void Define(IPermissionDefinitionContext context)
    {
        var myGroup = context.AddGroup(InventoryPermissions.GroupName, L("Permission:Inventory"));

        var ingredients = myGroup.AddPermission(InventoryPermissions.Ingredients.Default, L("Permission:Ingredients"));
        ingredients.AddChild(InventoryPermissions.Ingredients.Create, L("Permission:Create"));
        ingredients.AddChild(InventoryPermissions.Ingredients.Update, L("Permission:Edit"));
        ingredients.AddChild(InventoryPermissions.Ingredients.Delete, L("Permission:Delete"));
        ingredients.AddChild(InventoryPermissions.Ingredients.Activate, L("Permission:Activate"));
        ingredients.AddChild(InventoryPermissions.Ingredients.Deactivate, L("Permission:Deactivate"));
        ingredients.AddChild(InventoryPermissions.Ingredients.Lookup, L("Permission:Lookup"));
    }

    private static LocalizableString L(string name)
    {
        return LocalizableString.Create<InventoryResource>(name);
    }
}
