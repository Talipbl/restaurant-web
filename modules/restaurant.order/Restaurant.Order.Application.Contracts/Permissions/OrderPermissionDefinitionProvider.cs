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
        }

        private static LocalizableString L(string name)
        {
            return LocalizableString.Create<OrderResource>(name);
        }
    }
}
