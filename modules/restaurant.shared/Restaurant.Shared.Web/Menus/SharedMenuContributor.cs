using Restaurant.Shared.Localization;
using Restaurant.Shared.Permissions;
using System.Threading.Tasks;
using Volo.Abp.Authorization.Permissions;
using Volo.Abp.UI.Navigation;
using static Restaurant.Shared.Permissions.SharedPermissions;

namespace Restaurant.Shared.Web.Menus;

public class SharedMenuContributor : IMenuContributor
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
        //Add main menu items.
        //context.Menu.AddItem(new ApplicationMenuItem(SharedMenus.Prefix, displayName: "Shared", "~/Shared", icon: "fa fa-globe"));

        var l = context.GetLocalizer<SharedResource>();

        context.Menu.AddItem(
            new ApplicationMenuItem(
                SharedMenus.Prefix,
                l["Menu:Shared"].Value,
                icon: "fa fa-sitemap"
            )
            .RequireAuthenticated() //Requires authentication to display the menu item.
            .RequirePermissions(OrganizationUnits.Default) //Requires Shared permission to display the menu item.
            .AddItem(
                new ApplicationMenuItem(
                    SharedMenus.OrganizationUnits,
                    l["Menu:OrganizationUnits"].Value,
                    url: "/Shared/OrganizationUnits",
                    icon: "fa fa-building"
                )
            )
        );

        return Task.CompletedTask;
    }
}
