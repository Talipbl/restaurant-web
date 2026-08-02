using System.Threading.Tasks;
using Restaurant.Order.Localization;
using Volo.Abp.Authorization.Permissions;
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
            .RequireAuthenticated();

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

        context.Menu.AddItem(orderMenu);

        return Task.CompletedTask;
    }
}
