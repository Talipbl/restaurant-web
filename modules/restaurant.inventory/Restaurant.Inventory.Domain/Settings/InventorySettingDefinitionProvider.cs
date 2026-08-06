using Restaurant.Inventory.Localization;
using Volo.Abp.Localization;
using Volo.Abp.Settings;

namespace Restaurant.Inventory.Settings;

public class InventorySettingDefinitionProvider : SettingDefinitionProvider
{
    public override void Define(ISettingDefinitionContext context)
    {
        context.Add(
            new SettingDefinition(
                InventorySettings.AllowNegativeStock,
                defaultValue: "false",
                displayName: L("Setting:AllowNegativeStock"),
                isVisibleToClients: true
            )
        );

        context.Add(
            new SettingDefinition(
                InventorySettings.DefaultWasteRate,
                defaultValue: "0",
                displayName: L("Setting:DefaultWasteRate"),
                isVisibleToClients: true
            )
        );

        context.Add(
            new SettingDefinition(
                InventorySettings.RejectSaleWithoutRecipe,
                defaultValue: "false",
                displayName: L("Setting:RejectSaleWithoutRecipe"),
                isVisibleToClients: true
            )
        );

        context.Add(
            new SettingDefinition(
                InventorySettings.PriceDeviationWarningThreshold,
                defaultValue: "10",
                displayName: L("Setting:PriceDeviationWarningThreshold"),
                isVisibleToClients: true
            )
        );
    }

    private static LocalizableString L(string name)
    {
        return LocalizableString.Create<InventoryResource>(name);
    }
}
