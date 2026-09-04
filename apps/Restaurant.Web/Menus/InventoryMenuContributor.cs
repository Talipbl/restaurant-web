using System.Threading.Tasks;
using Restaurant.Inventory.Features;
using Restaurant.Inventory.Localization;
using Restaurant.Inventory.Permissions;
using Volo.Abp.Authorization.Permissions;
using Volo.Abp.Features;
using Volo.Abp.UI.Navigation;

namespace Restaurant.Inventory.Web.Menus;

public class InventoryMenuContributor : IMenuContributor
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
        var l = context.GetLocalizer<InventoryResource>();
        var inventoryMenu = new ApplicationMenuItem(
                InventoryMenus.Prefix,
                displayName: l["Menu:Inventory"],
                icon: "fa fa-warehouse"
            )
            .RequireAuthenticated()
            .RequireFeatures(InventoryFeatures.GroupName);

        inventoryMenu.AddItem(
            new ApplicationMenuItem(
                InventoryMenus.Ingredients,
                displayName: l["Ingredients"],
                "~/Ingredients",
                icon: "fa fa-carrot"
            )
            .RequirePermissions(InventoryPermissions.Ingredients.Default));

        inventoryMenu.AddItem(
            new ApplicationMenuItem(
                InventoryMenus.LowStockIngredients,
                displayName: l["LowStockIngredients"],
                "~/LowStockIngredients",
                icon: "fa fa-triangle-exclamation"
            )
            .RequirePermissions(InventoryPermissions.Ingredients.View));

        inventoryMenu.AddItem(
            new ApplicationMenuItem(
                InventoryMenus.Suppliers,
                displayName: l["Suppliers"],
                "~/Suppliers",
                icon: "fa fa-truck"
            )
            .RequirePermissions(InventoryPermissions.Suppliers.Default));

        inventoryMenu.AddItem(
            new ApplicationMenuItem(
                InventoryMenus.StockTransactions,
                displayName: l["StockTransactions"],
                "~/StockTransactions",
                icon: "fa fa-arrow-right-arrow-left"
            )
            .RequirePermissions(InventoryPermissions.StockTransactions.Default));

        inventoryMenu.AddItem(
            new ApplicationMenuItem(
                InventoryMenus.PurchaseOrders,
                displayName: l["PurchaseOrders"],
                "~/PurchaseOrders",
                icon: "fa fa-file-invoice"
            )
            .RequirePermissions(ProcurementPermissions.PurchaseOrders.Default));

        inventoryMenu.AddItem(
            new ApplicationMenuItem(
                InventoryMenus.GoodsReceipts,
                displayName: l["GoodsReceipts"],
                "~/GoodsReceipts",
                icon: "fa fa-truck-ramp-box"
            )
            .RequirePermissions(ProcurementPermissions.GoodsReceipts.Default));

        inventoryMenu.AddItem(
            new ApplicationMenuItem(
                InventoryMenus.OrderSuggestions,
                displayName: l["OrderSuggestions"],
                "~/OrderSuggestions",
                icon: "fa fa-cart-plus"
            )
            .RequirePermissions(ProcurementPermissions.OrderSuggestions.Default));

        inventoryMenu.AddItem(
            new ApplicationMenuItem(
                InventoryMenus.StockCounts,
                displayName: l["StockCounts"],
                "~/StockCounts",
                icon: "fa fa-clipboard-check"
            )
            .RequirePermissions(InventoryPermissions.StockCounts.Default));

        inventoryMenu.AddItem(
            new ApplicationMenuItem(
                InventoryMenus.StockTransfers,
                displayName: l["StockTransfers"],
                "~/StockTransfers",
                icon: "fa fa-truck-arrow-right"
            )
            .RequirePermissions(InventoryPermissions.StockTransfers.Default));

        inventoryMenu.AddItem(
            new ApplicationMenuItem(
                InventoryMenus.ProductionOrders,
                displayName: l["ProductionOrders"],
                "~/ProductionOrders",
                icon: "fa fa-industry"
            )
            .RequirePermissions(InventoryPermissions.ProductionOrders.Default));

        inventoryMenu.AddItem(
            new ApplicationMenuItem(
                InventoryMenus.ExpiringBatches,
                displayName: l["ExpiringBatches"],
                "~/ExpiringBatches",
                icon: "fa fa-calendar-xmark"
            )
            .RequirePermissions(InventoryPermissions.StockBatches.View));

        inventoryMenu.AddItem(
            new ApplicationMenuItem(
                InventoryMenus.CostTrend,
                displayName: l["CostTrend"],
                "~/CostTrend",
                icon: "fa fa-arrow-trend-up"
            )
            .RequirePermissions(InventoryPermissions.CostReports.View));

        context.Menu.AddItem(inventoryMenu);

        return Task.CompletedTask;
    }
}
