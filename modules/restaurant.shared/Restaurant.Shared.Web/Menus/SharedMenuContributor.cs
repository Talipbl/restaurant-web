using Restaurant.Shared.Localization;
using System.Threading.Tasks;
using Volo.Abp.UI.Navigation;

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
            ).AddItem(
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
