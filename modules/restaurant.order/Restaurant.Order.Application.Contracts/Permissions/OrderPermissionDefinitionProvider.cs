using Restaurant.Order.Features;
using Restaurant.Order.Localization;
using Volo.Abp.Authorization.Permissions;
using Volo.Abp.Features;
using Volo.Abp.Localization;

namespace Restaurant.Order
{
    public class OrderPermissionDefinitionProvider : PermissionDefinitionProvider
    {
        public override void Define(IPermissionDefinitionContext context)
        {
            var myGroup = context.AddGroup(OrderPermissions.GroupName, L("Permission:Order"));

            var orders = myGroup.AddPermission(OrderPermissions.Orders.Default, L("Permission:Orders"));
            orders.AddChild(OrderPermissions.Orders.View, L("Permission:View"));
            orders.AddChild(OrderPermissions.Orders.Create, L("Permission:Create"));
            orders.AddChild(OrderPermissions.Orders.AddLine, L("Permission:AddLine"));
            orders.AddChild(OrderPermissions.Orders.RemoveLine, L("Permission:RemoveLine"));
            orders.AddChild(OrderPermissions.Orders.Close, L("Permission:Close"));
            orders.AddChild(OrderPermissions.Orders.Cancel, L("Permission:Cancel"));
            orders.AddChild(OrderPermissions.Orders.FireToKitchen, L("Permission:FireToKitchen"));
            orders.AddChild(OrderPermissions.Orders.MarkReady, L("Permission:MarkReady"));
            orders.AddChild(OrderPermissions.Orders.MarkDelivered, L("Permission:MarkDelivered"));
            orders.AddChild(OrderPermissions.Orders.DeliverDirectly, L("Permission:DeliverDirectly"));
            orders.AddChild(OrderPermissions.Orders.Void, L("Permission:Void"));
            orders.AddChild(OrderPermissions.Orders.Comp, L("Permission:Comp"));
            orders.AddChild(OrderPermissions.Orders.Waste, L("Permission:Waste"));
            orders.AddChild(OrderPermissions.Orders.TakePayment, L("Permission:TakePayment"));
            orders.AddChild(OrderPermissions.Orders.ManualReturn, L("Permission:ManualReturn"));
            orders.AddChild(OrderPermissions.Orders.ApplyDiscount, L("Permission:ApplyDiscount"));
            orders.AddChild(OrderPermissions.Orders.TransferOwnership, L("Permission:TransferOwnership"));
            orders.AddChild(OrderPermissions.Orders.ViewDiscountMarginReport, L("Permission:ViewDiscountMarginReport"));
            orders.AddChild(OrderPermissions.Orders.ViewOrderReport, L("Permission:ViewOrderReport"));
            orders.AddChild(OrderPermissions.Orders.ViewCampaignUsageReport, L("Permission:ViewCampaignUsageReport"));
            orders.AddChild(OrderPermissions.Orders.ViewVoidCompWasteReport, L("Permission:ViewVoidCompWasteReport"));
            orders.AddChild(OrderPermissions.Orders.ViewTableTurnoverReport, L("Permission:ViewTableTurnoverReport"));
            orders.AddChild(OrderPermissions.Orders.ViewTipReport, L("Permission:ViewTipReport"));
            orders.AddChild(OrderPermissions.Orders.ViewStaffPerformanceReport, L("Permission:ViewStaffPerformanceReport"));

            var tables = myGroup.AddPermission(OrderPermissions.Tables.Default, L("Permission:Tables"));
            tables.AddChild(OrderPermissions.Tables.View, L("Permission:View"));
            tables.AddChild(OrderPermissions.Tables.Create, L("Permission:Create"));
            tables.AddChild(OrderPermissions.Tables.Update, L("Permission:Update"));
            tables.AddChild(OrderPermissions.Tables.Delete, L("Permission:Delete"));

            // bkz. REST-261 - RequireFeatures parent-child izin ağacında miras almıyor, her alt izne tek tek uygulanır.
            foreach (var permission in new[] { orders, tables })
            {
                RequireFeaturesRecursively(permission, OrderFeatures.GroupName);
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
            return LocalizableString.Create<OrderResource>(name);
        }
    }
}
