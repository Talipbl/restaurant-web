using Restaurant.Shared.Constants;
using Restaurant.Shared.Localization;
using Volo.Abp.Localization;
using Volo.Abp.Settings;

namespace Restaurant.Shared.Settings;

public class SharedSettingDefinitionProvider : SettingDefinitionProvider
{
    public override void Define(ISettingDefinitionContext context)
    {
        /* Define module settings here.
         * Use names from SharedSettings class.
         */

        context.Add(
            new SettingDefinition(
                SharedSettings.CurrentOrganizationUnitId,
                defaultValue: null,
                displayName: L("Setting:CurrentOrganizationUnitId"),
                isVisibleToClients: true // UI config olarak göstermek istemiyorsan false
            )
        );

        context.Add(
            new SettingDefinition(
                SharedSettings.TipsCountTowardCash,
                defaultValue: "true",
                displayName: L("Setting:TipsCountTowardCash"),
                isVisibleToClients: true
            )
        );

        // bkz. REST-229 - varsayılan 20 dakika.
        context.Add(
            new SettingDefinition(
                SharedSettings.KitchenPrepTimeThresholdMinutes,
                defaultValue: "20",
                displayName: L("Setting:KitchenPrepTimeThresholdMinutes"),
                isVisibleToClients: true
            )
        );

        // bkz. REST-231 - varsayılan 5 deneme.
        context.Add(
            new SettingDefinition(
                SharedSettings.MaxPinUnlockAttempts,
                defaultValue: "5",
                displayName: L("Setting:MaxPinUnlockAttempts"),
                isVisibleToClients: true
            )
        );
    }

    private static LocalizableString L(string name)
    {
        return LocalizableString.Create<SharedResource>(name);
    }
}
