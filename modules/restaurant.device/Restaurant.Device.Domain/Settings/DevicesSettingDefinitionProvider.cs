using Restaurant.Devices.ChannelHealth;
using Restaurant.Devices.Localization;
using System.Collections.Generic;
using System.Globalization;
using Volo.Abp.Localization;
using Volo.Abp.Settings;

namespace Restaurant.Devices
{
    public class DevicesSettingDefinitionProvider : SettingDefinitionProvider
    {
        /// <summary>
        /// bkz. REST-330 - kanal bayatlık eşiklerinin varsayılanları (dakika). Senkron kanallarında
        /// kutunun kendi bayatlık eşiğiyle (<c>*SyncOptions.StaleThreshold</c>) aynı tutuldu; iki
        /// taraf farklı eşik kullansaydı kasiyer "güncel" görürken merkez "bayat" görürdü.
        /// </summary>
        public static readonly IReadOnlyDictionary<BranchBoxChannel, int> DefaultStaleThresholdMinutes =
            new Dictionary<BranchBoxChannel, int>
            {
                [BranchBoxChannel.Catalog] = 24 * 60,
                [BranchBoxChannel.Identity] = 60,
                [BranchBoxChannel.Configuration] = 24 * 60,
                [BranchBoxChannel.Definitions] = 24 * 60,
                [BranchBoxChannel.StockCommands] = 30,
                [BranchBoxChannel.SoftwareRollout] = 24 * 60,
                [BranchBoxChannel.CertificateRotation] = 24 * 60,
                [BranchBoxChannel.BootstrapRecovery] = 60
            };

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

            // bkz. REST-330 - görünüm bayrağı; yazma her durumda yapılır (bkz. DevicesSettings).
            context.Add(
                new SettingDefinition(
                    DevicesSettings.ChannelHealthEnabled,
                    defaultValue: "false",
                    displayName: L("Setting:ChannelHealthEnabled"),
                    isVisibleToClients: false
                )
            );

            // bkz. REST-331 - davranış değiştiren kanal: varsayılan kapalı.
            context.Add(
                new SettingDefinition(
                    DevicesSettings.RolloutEnabled,
                    defaultValue: "false",
                    displayName: L("Setting:RolloutEnabled"),
                    isVisibleToClients: false
                )
            );

            // Açık kasa kontrolü zaten güncellemeyi engelliyor; pencere, "kasa kapalı ama
            // müşteri kapıda" saatlerini de dışarıda tutar.
            context.Add(
                new SettingDefinition(
                    DevicesSettings.RolloutMaintenanceWindowStart,
                    defaultValue: "03:00",
                    displayName: L("Setting:RolloutMaintenanceWindowStart"),
                    isVisibleToClients: false
                )
            );

            context.Add(
                new SettingDefinition(
                    DevicesSettings.RolloutMaintenanceWindowEnd,
                    defaultValue: "05:00",
                    displayName: L("Setting:RolloutMaintenanceWindowEnd"),
                    isVisibleToClients: false
                )
            );

            // bkz. REST-331 Faz 4 - davranış değiştiren kanal: varsayılan kapalı.
            context.Add(
                new SettingDefinition(
                    DevicesSettings.CertificatesEnabled,
                    defaultValue: "false",
                    displayName: L("Setting:CertificatesEnabled"),
                    isVisibleToClients: false
                )
            );

            foreach (var (channel, minutes) in DefaultStaleThresholdMinutes)
            {
                context.Add(
                    new SettingDefinition(
                        DevicesSettings.ChannelStaleThresholdMinutes(channel),
                        defaultValue: minutes.ToString(CultureInfo.InvariantCulture),
                        displayName: L("Setting:ChannelStaleThresholdMinutes"),
                        isVisibleToClients: false
                    )
                );
            }
        }

        private static LocalizableString L(string name)
        {
            return LocalizableString.Create<DevicesResource>(name);
        }
    }
}
