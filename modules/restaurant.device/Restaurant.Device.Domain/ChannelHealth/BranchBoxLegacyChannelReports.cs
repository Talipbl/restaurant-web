using Restaurant.Devices.Entities;
using Restaurant.Devices.Enums;
using System.Collections.Generic;
using System.Globalization;

namespace Restaurant.Devices.ChannelHealth
{
    /// <summary>
    /// bkz. REST-330 - REST-330 öncesi kutunun düz heartbeat alanlarından kanal raporu türetir.
    ///
    /// <para>
    /// İki yerde kullanılır ve ikisi de AYNI eşlemeyi kullanmak zorundadır: eski sürüm kutunun
    /// canlı heartbeat'i ve mevcut kayıtların geriye doldurulması. Eşleme iki yerde ayrı
    /// yazılsaydı, aynı kutu backfill'den sonra bir renkte, ilk heartbeat'ten sonra başka renkte
    /// görünürdü.
    /// </para>
    ///
    /// <para>
    /// Eski kutu yalnız katalog, komut kuyruğu ve başlangıç aktarımı bildiriyordu; öteki
    /// kanallar için rapor ÜRETİLMEZ ve ekranda <c>Unknown</c> görünürler — tahmin
    /// yürütmek, bilinmeyeni sağlıklı göstermek olurdu.
    /// </para>
    /// </summary>
    public static class BranchBoxLegacyChannelReports
    {
        /// <summary>Düz alanlardan türetilmiş raporların yetenek sürümü.</summary>
        public const int LegacyCapabilityVersion = 1;

        public static IReadOnlyList<BranchBoxChannelReport> FromBox(BranchBox box)
        {
            var reports = new List<BranchBoxChannelReport>
            {
                new()
                {
                    Channel = BranchBoxChannel.Catalog,
                    CapabilityVersion = LegacyCapabilityVersion,
                    AppliedVersion = box.CatalogVersion?.ToString("O", CultureInfo.InvariantCulture),
                    LastAttemptAt = box.CatalogLastAttemptAt,
                    LastSuccessAt = box.CatalogLastSuccessAt,
                    AgeSeconds = box.CatalogAgeSeconds,
                    ConsecutiveFailureCount = box.CatalogConsecutiveFailureCount,
                    ErrorCode = box.CatalogConsecutiveFailureCount > 0
                        ? BranchBoxChannelErrorCodes.SyncFailed(BranchBoxChannel.Catalog)
                        : null
                },
                new()
                {
                    Channel = BranchBoxChannel.StockCommands,
                    CapabilityVersion = LegacyCapabilityVersion,
                    LastSuccessAt = box.LastCommandSyncSuccessAt,
                    PendingCount = box.PendingSyncCommandCount,
                    OldestPendingAgeSeconds = box.OldestPendingSyncCommandAgeSeconds,
                    DeadLetterCount = box.DeadLetteredSyncCommandCount
                }
            };

            if (box.BootstrapRunStatus.HasValue)
            {
                reports.Add(FromBootstrap(box));
            }

            return reports;
        }

        private static BranchBoxChannelReport FromBootstrap(BranchBox box)
        {
            var report = new BranchBoxChannelReport
            {
                Channel = BranchBoxChannel.BootstrapRecovery,
                CapabilityVersion = LegacyCapabilityVersion,
                AppliedVersion = box.BootstrapRunPackageId?.ToString(),
                LastAttemptAt = box.BootstrapRunLastAppliedAt ?? box.BootstrapRunStartedAt
            };

            switch (box.BootstrapRunStatus)
            {
                case BranchBoxBootstrapRunStatus.Completed:
                    report.LastSuccessAt = box.BootstrapRunLastAppliedAt ?? box.BootstrapRunStartedAt;
                    break;
                case BranchBoxBootstrapRunStatus.Failed:
                    report.ConsecutiveFailureCount = 1;
                    report.ErrorCode = box.BootstrapRunFailureCode
                        ?? BranchBoxChannelErrorCodes.SyncFailed(BranchBoxChannel.BootstrapRecovery);
                    break;
            }

            return report;
        }
    }
}
