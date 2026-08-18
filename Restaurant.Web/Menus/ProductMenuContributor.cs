using System.Threading.Tasks;
using Restaurant.Products.Localization;
using Restaurant.Products.Permissions;
using Volo.Abp.Authorization.Permissions;
using Volo.Abp.UI.Navigation;

namespace Restaurant.Products.Web.Menus;

public class ProductMenuContributor : IMenuContributor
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
        var l = context.GetLocalizer<ProductResource>();

        var productMenu = new ApplicationMenuItem(
                ProductMenus.Prefix,
                displayName: l["Menu:Product"],
                icon: "fa fa-box"
            )
            .RequireAuthenticated();

        productMenu.AddItem(
            new ApplicationMenuItem(
                ProductMenus.Products,
                displayName: l["Products"],
                "~/Products",
                icon: "fa fa-cube"
            )
            .RequirePermissions(ProductPermissions.Products.Default));

        productMenu.AddItem(
            new ApplicationMenuItem(
                ProductMenus.ProductCategories,
                displayName: l["ProductCategories"],
                "~/ProductCategories",
                icon: "fa fa-tags"
            )
            .RequirePermissions(ProductPermissions.ProductCategories.Default));

        productMenu.AddItem(
            new ApplicationMenuItem(
                ProductMenus.ModifierGroups,
                displayName: l["Menu:ModifierGroups"],
                "~/ModifierGroups",
                icon: "fa fa-list-check"
            )
            .RequirePermissions(ProductPermissions.Products.Default));

        productMenu.AddItem(
            new ApplicationMenuItem(
                ProductMenus.Menus,
                displayName: l["Menu:Menus"],
                "~/Menus",
                icon: "fa fa-calendar-days"
            )
            .RequirePermissions(ProductPermissions.Products.Default));

        productMenu.AddItem(
            new ApplicationMenuItem(
                ProductMenus.Campaigns,
                displayName: l["Menu:Campaigns"],
                "~/Campaigns",
                icon: "fa fa-percent"
            )
            .RequirePermissions(ProductPermissions.Products.Default));

        context.Menu.AddItem(productMenu);

        return Task.CompletedTask;
    }
}
