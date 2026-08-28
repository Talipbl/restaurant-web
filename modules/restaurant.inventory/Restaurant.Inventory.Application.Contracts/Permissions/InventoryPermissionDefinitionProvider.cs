using Restaurant.Inventory.Features;
using Volo.Abp.Authorization.Permissions;
using Volo.Abp.Features;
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

        var stockCounts = myGroup.AddPermission(InventoryPermissions.StockCounts.Default, L("Permission:StockCounts"));
        stockCounts.AddChild(InventoryPermissions.StockCounts.View, L("Permission:View"));
        stockCounts.AddChild(InventoryPermissions.StockCounts.Create, L("Permission:Create"));
        stockCounts.AddChild(InventoryPermissions.StockCounts.Start, L("Permission:Start"));
        stockCounts.AddChild(InventoryPermissions.StockCounts.Update, L("Permission:Edit"));
        stockCounts.AddChild(InventoryPermissions.StockCounts.Approve, L("Permission:Approve"));
        stockCounts.AddChild(InventoryPermissions.StockCounts.Cancel, L("Permission:Cancel"));
        stockCounts.AddChild(InventoryPermissions.StockCounts.ViewSystemStock, L("Permission:ViewSystemStock"));

        var stockTransfers = myGroup.AddPermission(InventoryPermissions.StockTransfers.Default, L("Permission:StockTransfers"));
        stockTransfers.AddChild(InventoryPermissions.StockTransfers.View, L("Permission:View"));
        stockTransfers.AddChild(InventoryPermissions.StockTransfers.Create, L("Permission:Create"));
        stockTransfers.AddChild(InventoryPermissions.StockTransfers.Send, L("Permission:Send"));
        stockTransfers.AddChild(InventoryPermissions.StockTransfers.Receive, L("Permission:Receive"));
        stockTransfers.AddChild(InventoryPermissions.StockTransfers.Cancel, L("Permission:Cancel"));

        var productionOrders = myGroup.AddPermission(InventoryPermissions.ProductionOrders.Default, L("Permission:ProductionOrders"));
        productionOrders.AddChild(InventoryPermissions.ProductionOrders.View, L("Permission:View"));
        productionOrders.AddChild(InventoryPermissions.ProductionOrders.Create, L("Permission:Create"));

        var settings = myGroup.AddPermission(InventoryPermissions.Settings.Default, L("Permission:Settings"));
        settings.AddChild(InventoryPermissions.Settings.Manage, L("Permission:Manage"));

        var stockBatches = myGroup.AddPermission(InventoryPermissions.StockBatches.Default, L("Permission:StockBatches"));
        stockBatches.AddChild(InventoryPermissions.StockBatches.View, L("Permission:View"));

        var costReports = myGroup.AddPermission(InventoryPermissions.CostReports.Default, L("Permission:CostReports"));
        costReports.AddChild(InventoryPermissions.CostReports.View, L("Permission:View"));

        var allergens = myGroup.AddPermission(InventoryPermissions.Allergens.Default, L("Permission:Allergens"));
        allergens.AddChild(InventoryPermissions.Allergens.View, L("Permission:View"));
        allergens.AddChild(InventoryPermissions.Allergens.ManageManualOverride, L("Permission:ManageManualOverride"));

        // bkz. REST-261 - RequireFeatures parent-child izin ağacında OTOMATİK miras almıyor (ABP
        // dokümantasyonu bunu garanti etmiyor), bu yüzden her alt izne de tek tek uygulanmalı.
        foreach (var permission in new[]
                 {
                     ingredients, suppliers, supplierIngredients, stockTransactions, stockCounts,
                     stockTransfers, productionOrders, settings, stockBatches, costReports, allergens
                 })
        {
            RequireFeaturesRecursively(permission, InventoryFeatures.GroupName);
        }
    }

    private static void RequireFeaturesRecursively(PermissionDefinition permission, params string[] features)
    {
        permission.RequireFeatures(features);
        foreach (var child in permission.Children)
        {
            RequireFeaturesRecursively(child, features);
        }
    }

    private static LocalizableString L(string name)
    {
        return LocalizableString.Create<InventoryResource>(name);
    }
}
