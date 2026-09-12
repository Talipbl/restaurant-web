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
        }

        private static LocalizableString L(string name)
        {
            return LocalizableString.Create<SyncResource>(name);
        }
    }
}
