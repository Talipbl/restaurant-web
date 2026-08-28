using Restaurant.Inventory.Features;
using Volo.Abp.Authorization.Permissions;
using Volo.Abp.Features;
using Volo.Abp.Localization;
using Restaurant.Inventory.Localization;

namespace Restaurant.Inventory.Permissions;

public class ProcurementPermissionDefinitionProvider : PermissionDefinitionProvider
{
    public override void Define(IPermissionDefinitionContext context)
    {
        var myGroup = context.AddGroup(ProcurementPermissions.GroupName, L("Permission:Procurement"));

        var purchaseOrders = myGroup.AddPermission(ProcurementPermissions.PurchaseOrders.Default, L("Permission:PurchaseOrders"));
        purchaseOrders.AddChild(ProcurementPermissions.PurchaseOrders.View, L("Permission:View"));
        purchaseOrders.AddChild(ProcurementPermissions.PurchaseOrders.Create, L("Permission:Create"));
        purchaseOrders.AddChild(ProcurementPermissions.PurchaseOrders.Update, L("Permission:Edit"));
        purchaseOrders.AddChild(ProcurementPermissions.PurchaseOrders.Delete, L("Permission:Delete"));
        purchaseOrders.AddChild(ProcurementPermissions.PurchaseOrders.SubmitForApproval, L("Permission:SubmitForApproval"));
        purchaseOrders.AddChild(ProcurementPermissions.PurchaseOrders.Approve, L("Permission:Approve"));
        purchaseOrders.AddChild(ProcurementPermissions.PurchaseOrders.RevertToDraft, L("Permission:RevertToDraft"));
        purchaseOrders.AddChild(ProcurementPermissions.PurchaseOrders.MarkAsSent, L("Permission:MarkAsSent"));
        purchaseOrders.AddChild(ProcurementPermissions.PurchaseOrders.Close, L("Permission:Close"));
        purchaseOrders.AddChild(ProcurementPermissions.PurchaseOrders.Cancel, L("Permission:Cancel"));

        var goodsReceipts = myGroup.AddPermission(ProcurementPermissions.GoodsReceipts.Default, L("Permission:GoodsReceipts"));
        goodsReceipts.AddChild(ProcurementPermissions.GoodsReceipts.View, L("Permission:View"));
        goodsReceipts.AddChild(ProcurementPermissions.GoodsReceipts.Create, L("Permission:Create"));

        var supplierReturns = myGroup.AddPermission(ProcurementPermissions.SupplierReturns.Default, L("Permission:SupplierReturns"));
        supplierReturns.AddChild(ProcurementPermissions.SupplierReturns.View, L("Permission:View"));
        supplierReturns.AddChild(ProcurementPermissions.SupplierReturns.Create, L("Permission:Create"));

        var orderSuggestions = myGroup.AddPermission(ProcurementPermissions.OrderSuggestions.Default, L("Permission:OrderSuggestions"));
        orderSuggestions.AddChild(ProcurementPermissions.OrderSuggestions.View, L("Permission:View"));

        // bkz. REST-261/REST-260 - Procurement, Inventory'nin ÇOCUĞU: ikisi de gerekli (Inventory
        // kapalıyken Procurement'ın tek başına açık kalması anlamsız). RequireFeatures parent-child
        // izin ağacında miras almadığından her alt izne tek tek uygulanır.
        foreach (var permission in new[] { purchaseOrders, goodsReceipts, supplierReturns, orderSuggestions })
        {
            RequireFeaturesRecursively(permission, InventoryFeatures.GroupName, InventoryFeatures.Procurement.Default);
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
