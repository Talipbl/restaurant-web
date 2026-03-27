using System.Threading.Tasks;
using Volo.Abp.Authorization.Permissions;
using Volo.Abp.UI.Navigation;

namespace Restaurant.Recipes.Web.Menus;

public class RecipeMenuContributor : IMenuContributor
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
        context.Menu.AddItem(
            new ApplicationMenuItem(
                RecipeMenus.Prefix, 
                displayName: "Recipe", "~/Recipe", icon: "fa fa-globe")
            .RequireAuthenticated());

        return Task.CompletedTask;
    }
}
