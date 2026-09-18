using Restaurant.Sync.Entities;
using Restaurant.Sync.Localization;
using System.Globalization;
using Volo.Abp.Localization;
using Volo.Abp.Settings;

namespace Restaurant.Sync
{
    public class SyncSettingDefinitionProvider : SettingDefinitionProvider
    {
        public override void Define(ISettingDefinitionContext context)
        {
            // Kiracı bazında değiştirilebilir: onay ile geçiş arasındaki pencere işletmeden
            // işletmeye değişir. İstemciye açılmaz — bu bir yönetim parametresidir, POS ekranının
            // davranışını belirlemez.
            context.Add(
                new SettingDefinition(
                    SyncSettings.CutoverAuthorizationLifetimeInHours,
                    defaultValue: BranchBoxCutoverAuthorizationConsts.DefaultLifetimeInHours
                        .ToString(CultureInfo.InvariantCulture),
                    displayName: L("Setting:CutoverAuthorizationLifetimeInHours"),
                    isVisibleToClients: false));

            // bkz. REST-326 - sürekli yapılandırma kanalı. Varsayılan KAPALI: davranış
            // değiştiren bir geçiş, önce sahada gözlenip sonra açılır. Bayrak kiracı bazında
            // değerlendirilir ve BULUTTA okunur (bkz. SyncSettings.ConfigurationSyncEnabled).
            context.Add(
                new SettingDefinition(
                    SyncSettings.ConfigurationSyncEnabled,
                    defaultValue: "false",
                    displayName: L("Setting:ConfigurationSyncEnabled"),
                    isVisibleToClients: false));

            context.Add(
                new SettingDefinition(
                    SyncSettings.DefinitionSyncEnabled,
                    defaultValue: "false",
                    displayName: L("Setting:DefinitionSyncEnabled"),
                    isVisibleToClients: false));

            context.Add(
                new SettingDefinition(
                    SyncSettings.CatalogChangeFeedEnabled,
                    defaultValue: "false",
                    displayName: L("Setting:CatalogChangeFeedEnabled"),
                    isVisibleToClients: false),
                new SettingDefinition(
                    SyncSettings.IdentityChangeFeedEnabled,
                    defaultValue: "false",
                    displayName: L("Setting:IdentityChangeFeedEnabled"),
                    isVisibleToClients: false));

            context.Add(
                new SettingDefinition(
                    SyncSettings.InventoryCommandRoutingEnabled,
                    defaultValue: "false",
                    displayName: L("Setting:InventoryCommandRoutingEnabled"),
                    isVisibleToClients: false));
        }

        private static LocalizableString L(string name)
        {
            return LocalizableString.Create<SyncResource>(name);
        }
    }
}
