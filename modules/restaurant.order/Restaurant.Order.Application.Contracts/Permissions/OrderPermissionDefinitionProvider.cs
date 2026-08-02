using Restaurant.Order.Localization;
using Volo.Abp.Authorization.Permissions;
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

            var tables = myGroup.AddPermission(OrderPermissions.Tables.Default, L("Permission:Tables"));
            tables.AddChild(OrderPermissions.Tables.View, L("Permission:View"));
            tables.AddChild(OrderPermissions.Tables.Create, L("Permission:Create"));
            tables.AddChild(OrderPermissions.Tables.Update, L("Permission:Update"));
            tables.AddChild(OrderPermissions.Tables.Delete, L("Permission:Delete"));
        }

        private static LocalizableString L(string name)
        {
            return LocalizableString.Create<OrderResource>(name);
        }
    }
}
