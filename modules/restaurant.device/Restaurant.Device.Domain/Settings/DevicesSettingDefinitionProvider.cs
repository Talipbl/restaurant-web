using Restaurant.Devices.Localization;
using Volo.Abp.Localization;
using Volo.Abp.Settings;

namespace Restaurant.Devices
{
    public class DevicesSettingDefinitionProvider : SettingDefinitionProvider
    {
        public override void Define(ISettingDefinitionContext context)
        {
            // bkz. REST-319 - davranış değiştiren yenilik varsayılan KAPALI gelir; önce backfill,
            // sonra bayrak (bkz. CLAUDE.md). İstemciye açılmaz: bu bir kurulum/rollout anahtarıdır,
            // POS ekranının davranışını belirlemez.
            context.Add(
                new SettingDefinition(
                    DevicesSettings.RequireBootstrapBeforeActivation,
                    defaultValue: "false",
                    displayName: L("Setting:RequireBootstrapBeforeActivation"),
                    isVisibleToClients: false
                )
            );
        }

        private static LocalizableString L(string name)
        {
            return LocalizableString.Create<DevicesResource>(name);
        }
    }
}
