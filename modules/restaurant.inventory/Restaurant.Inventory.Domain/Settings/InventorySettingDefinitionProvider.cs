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
                InventorySettings.CaptureFrozenConsumptionPlans,
                defaultValue: "false",
                displayName: L("Setting:CaptureFrozenConsumptionPlans"),
                isVisibleToClients: false
            )
        );

        context.Add(
            new SettingDefinition(
                InventorySettings.UseFrozenConsumptionPlans,
                defaultValue: "false",
                displayName: L("Setting:UseFrozenConsumptionPlans"),
                isVisibleToClients: false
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

        context.Add(
            new SettingDefinition(
                InventorySettings.ConsumptionLookbackDays,
                defaultValue: "30",
                displayName: L("Setting:ConsumptionLookbackDays"),
                isVisibleToClients: true
            )
        );

        context.Add(
            new SettingDefinition(
                InventorySettings.SafetyStockDays,
                defaultValue: "3",
                displayName: L("Setting:SafetyStockDays"),
                isVisibleToClients: true
            )
        );

        context.Add(
            new SettingDefinition(
                InventorySettings.DefaultLeadTimeDays,
                defaultValue: "7",
                displayName: L("Setting:DefaultLeadTimeDays"),
                isVisibleToClients: true
            )
        );

        context.Add(
            new SettingDefinition(
                InventorySettings.ExpirationWarningDays,
                defaultValue: "7",
                displayName: L("Setting:ExpirationWarningDays"),
                isVisibleToClients: true
            )
        );
    }

    private static LocalizableString L(string name)
    {
        return LocalizableString.Create<InventoryResource>(name);
    }
}
