using System.Threading.Tasks;
using Restaurant.Order.Features;
using Restaurant.Order.Localization;
using Volo.Abp.Authorization.Permissions;
using Volo.Abp.Features;
using Volo.Abp.UI.Navigation;

namespace Restaurant.Order.Web.Menus;

public class OrderMenuContributor : IMenuContributor
{
    public async Task ConfigureMenuAsync(MenuConfigurationContext context)
    {
        if (context.Menu.Name == StandardMenus.Main)
        {
            await ConfigureMainMenuAsync(context);
        }
    }

    private Task ConfigureMainMenuAsync(MenuConfigurationContext context)
    {
        var l = context.GetLocalizer<OrderResource>();

        var orderMenu = new ApplicationMenuItem(
                OrderMenus.Prefix,
                displayName: l["Menu:Order"],
                icon: "fa fa-receipt"
            )
            .RequireAuthenticated()
            .RequireFeatures(OrderFeatures.GroupName);

        orderMenu.AddItem(
            new ApplicationMenuItem(
                OrderMenus.Orders,
                displayName: l["Orders"],
                "~/Orders",
                icon: "fa fa-receipt"
            )
            .RequirePermissions(OrderPermissions.Orders.Default));

        orderMenu.AddItem(
            new ApplicationMenuItem(
                OrderMenus.Tables,
                displayName: l["Tables"],
                "~/Tables",
                icon: "fa fa-chair"
            )
            .RequirePermissions(OrderPermissions.Tables.Default));

        orderMenu.AddItem(
            new ApplicationMenuItem(
                OrderMenus.DiscountMarginReport,
                displayName: l["DiscountMarginReport"],
                "~/Reports/DiscountMargin",
                icon: "fa fa-chart-line"
            )
            .RequirePermissions(OrderPermissions.Orders.ViewDiscountMarginReport));

        context.Menu.AddItem(orderMenu);

        return Task.CompletedTask;
    }
}
