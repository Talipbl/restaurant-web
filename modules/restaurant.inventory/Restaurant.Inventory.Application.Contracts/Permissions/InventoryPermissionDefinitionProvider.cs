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
        ingredients.AddChild(InventoryPermissions.Ingredients.View, L("Permission:View"));
        ingredients.AddChild(InventoryPermissions.Ingredients.Create, L("Permission:Create"));
        ingredients.AddChild(InventoryPermissions.Ingredients.Update, L("Permission:Edit"));
        ingredients.AddChild(InventoryPermissions.Ingredients.Delete, L("Permission:Delete"));
        ingredients.AddChild(InventoryPermissions.Ingredients.Activate, L("Permission:Activate"));
        ingredients.AddChild(InventoryPermissions.Ingredients.Deactivate, L("Permission:Deactivate"));
        ingredients.AddChild(InventoryPermissions.Ingredients.Lookup, L("Permission:Lookup"));

        var suppliers = myGroup.AddPermission(InventoryPermissions.Suppliers.Default, L("Permission:Suppliers"));
        suppliers.AddChild(InventoryPermissions.Suppliers.Create, L("Permission:Create"));
        suppliers.AddChild(InventoryPermissions.Suppliers.Update, L("Permission:Edit"));
        suppliers.AddChild(InventoryPermissions.Suppliers.Delete, L("Permission:Delete"));
        suppliers.AddChild(InventoryPermissions.Suppliers.Activate, L("Permission:Activate"));
        suppliers.AddChild(InventoryPermissions.Suppliers.Deactivate, L("Permission:Deactivate"));

        var supplierIngredients = myGroup.AddPermission(InventoryPermissions.SupplierIngredients.Default, L("Permission:SupplierIngredients"));
        supplierIngredients.AddChild(InventoryPermissions.SupplierIngredients.View, L("Permission:View"));
        supplierIngredients.AddChild(InventoryPermissions.SupplierIngredients.Create, L("Permission:Create"));
        supplierIngredients.AddChild(InventoryPermissions.SupplierIngredients.Update, L("Permission:Edit"));
        supplierIngredients.AddChild(InventoryPermissions.SupplierIngredients.Delete, L("Permission:Delete"));

        var stockTransactions = myGroup.AddPermission(InventoryPermissions.StockTransactions.Default, L("Permission:StockTransactions"));
        stockTransactions.AddChild(InventoryPermissions.StockTransactions.Create, L("Permission:Create"));

        var settings = myGroup.AddPermission(InventoryPermissions.Settings.Default, L("Permission:Settings"));
        settings.AddChild(InventoryPermissions.Settings.Manage, L("Permission:Manage"));
    }

    private static LocalizableString L(string name)
    {
        return LocalizableString.Create<InventoryResource>(name);
    }
}
