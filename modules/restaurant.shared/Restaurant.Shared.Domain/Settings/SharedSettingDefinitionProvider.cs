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
    }

    private static LocalizableString L(string name)
    {
        return LocalizableString.Create<SharedResource>(name);
    }
}
