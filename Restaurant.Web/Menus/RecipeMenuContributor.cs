using System.Threading.Tasks;
using Restaurant.Recipes.Features;
using Restaurant.Recipes.Localization;
using Restaurant.Recipes.Permissions;
using Volo.Abp.Authorization.Permissions;
using Volo.Abp.Features;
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
        var l = context.GetLocalizer<RecipeResource>();

        context.Menu.AddItem(
            new ApplicationMenuItem(
                RecipeMenus.Recipes,
                displayName: l["Menu:Recipe"],
                "~/Recipes",
                icon: "fa fa-utensils"
            )
            .RequirePermissions(RecipePermissions.Recipes.Default)
            .RequireFeatures(RecipeFeatures.GroupName));

        return Task.CompletedTask;
    }
}
