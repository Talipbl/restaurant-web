using Microsoft.EntityFrameworkCore;
using Restaurant.Devices.Certificates;
using Restaurant.Devices.ChannelHealth;
using Restaurant.Devices.Entities;
using Restaurant.Devices.Rollout;
using Volo.Abp;
using Volo.Abp.EntityFrameworkCore.Modeling;

namespace Restaurant.Devices.EntityFrameworkCore;

public static class DevicesDbContextModelCreatingExtensions
{
    public static void ConfigureDevices(this ModelBuilder builder)
    {
        Check.NotNull(builder, nameof(builder));

        builder.Entity<BranchBox>(b =>
        {
            b.ToTable(DevicesDbProperties.DbTablePrefix + "BranchBoxes", DevicesDbProperties.DbSchema);

            b.ConfigureByConvention();

            b.Property(x => x.Name).IsRequired().HasMaxLength(BranchBoxConsts.MaxNameLength);
            b.Property(x => x.Status).HasConversion<int>().IsRequired();
            b.Property(x => x.ClockStatus).HasConversion<int>().IsRequired();

            // Mevcut kutular genel halkaya düşer; erken halkaya alma bilinçli karar.
            b.Property(x => x.Ring).HasConversion<int>().IsRequired().HasDefaultValue(BranchBoxRing.General);
            b.Property(x => x.ReportedVersion).HasMaxLength(BranchBoxConsts.MaxVersionLength);
            b.Property(x => x.OperatingSystem).HasMaxLength(BranchBoxConsts.MaxOperatingSystemLength);
            b.Property(x => x.LastErrorSummary).HasMaxLength(BranchBoxConsts.MaxErrorSummaryLength);
            b.Property(x => x.RevokeReason).HasMaxLength(BranchBoxConsts.MaxReasonLength);
            b.Property(x => x.IsEmergencyRevoked).IsRequired();

            // Maskelenmiş hata kodu; serbest metin için değil.
            b.Property(x => x.BootstrapFailureCode).HasMaxLength(BranchBoxConsts.MaxFailureCodeLength);

            // Kutunun heartbeat ile bildirdiği aktarım ilerlemesi.
            b.Property(x => x.BootstrapRunStatus).HasConversion<int?>();
            b.Property(x => x.BootstrapRunCurrentSectionName)
                .HasMaxLength(BranchBoxConsts.MaxSectionNameLength);
            b.Property(x => x.BootstrapRunFailureCode)
                .HasMaxLength(BranchBoxConsts.MaxFailureCodeLength);
            b.Property(x => x.ReportedLanAddresses)
                .HasMaxLength(BranchBoxCertificateConsts.MaxReportedLanAddressesLength);

            // Bir şubede aynı anda tek AKTİF kutu olabilir: kutu o şubenin tek yazma otoritesidir.
            // Filtre Status'ü içerir, böylece arızalı kutu iptal edilip yenisi kurulabilir.
            b.HasIndex(x => new { x.TenantId, x.OrganizationUnitId })
                .IsUnique()
                .HasFilter("[IsDeleted] = 0 AND [Status] <> 3")
                .HasDatabaseName("IX_Devices_BranchBoxes_TenantId_OrganizationUnitId_Active");
        });

        builder.Entity<BranchBoxEnrollmentToken>(b =>
        {
            b.ToTable(DevicesDbProperties.DbTablePrefix + "BranchBoxEnrollmentTokens", DevicesDbProperties.DbSchema);

            b.ConfigureByConvention();

            b.Property(x => x.TokenHash).IsRequired();

            b.HasIndex(x => x.BranchBoxId)
                .HasDatabaseName("IX_Devices_BranchBoxEnrollmentTokens_BoxId");
        });

        // Şubenin sahipliğini değiştiren (ya da değiştirmeye çalışan)
        // operasyonların izi. Reddedilen denemeler de burada.
        builder.Entity<BranchBoxLifecycleAuditLog>(b =>
        {
            b.ToTable(DevicesDbProperties.DbTablePrefix + "BranchBoxLifecycleAuditLogs", DevicesDbProperties.DbSchema);

            b.ConfigureByConvention();

            b.Property(x => x.Operation).HasConversion<int>().IsRequired();
            b.Property(x => x.ActorSide).HasConversion<int>().IsRequired();
            b.Property(x => x.FailureCode).HasMaxLength(BranchBoxLifecycleAuditLogConsts.MaxFailureCodeLength);
            b.Property(x => x.Reason).HasMaxLength(BranchBoxLifecycleAuditLogConsts.MaxReasonLength);

            // "Bu şubede ne oldu" en sık sorulan soru; zaman sırasıyla okunur.
            b.HasIndex(x => new { x.OrganizationUnitId, x.CreationTime })
                .HasDatabaseName("IX_Devices_BranchBoxLifecycleAuditLogs_OrganizationUnitId_CreationTime");

            b.HasIndex(x => new { x.BranchBoxId, x.CreationTime })
                .HasDatabaseName("IX_Devices_BranchBoxLifecycleAuditLogs_BranchBoxId_CreationTime");
        });

        // Kanal bazlı sağlık projeksiyonu; kutu + kanal başına tek satır.
        builder.Entity<BranchBoxChannelHealth>(b =>
        {
            b.ToTable(DevicesDbProperties.DbTablePrefix + "BranchBoxChannelHealths", DevicesDbProperties.DbSchema);

            b.ConfigureByConvention();

            b.Property(x => x.Channel).HasConversion<int>().IsRequired();
            b.Property(x => x.AppliedVersion).HasMaxLength(BranchBoxChannelHealthConsts.MaxAppliedVersionLength);
            b.Property(x => x.ServedTargetVersion).HasMaxLength(BranchBoxChannelHealthConsts.MaxAppliedVersionLength);
            b.Property(x => x.ErrorCode).HasMaxLength(BranchBoxChannelHealthConsts.MaxErrorCodeLength);
            b.Property(x => x.ErrorSummary).HasMaxLength(BranchBoxChannelHealthConsts.MaxErrorSummaryLength);
            b.Property(x => x.CorrelationId).HasMaxLength(BranchBoxChannelHealthConsts.MaxCorrelationIdLength);

            // Upsert'in doğal anahtarı. TenantId nullable olduğu için EF sessizce
            // "[TenantId] IS NOT NULL" filtresi eklerdi; HasFilter(null) ile kaldırılıyor
            // (bkz. CLAUDE.md → nullable unique index).
            b.HasIndex(x => new { x.TenantId, x.OrganizationUnitId, x.BranchBoxId, x.Channel })
                .IsUnique()
                .HasFilter(null)
                .HasDatabaseName("IX_Devices_BranchBoxChannelHealths_Tenant_Ou_Box_Channel");

            b.HasIndex(x => x.BranchBoxId)
                .HasDatabaseName("IX_Devices_BranchBoxChannelHealths_BoxId");
        });

        builder.Entity<BranchBoxChannelHealthHistory>(b =>
        {
            b.ToTable(DevicesDbProperties.DbTablePrefix + "BranchBoxChannelHealthHistories", DevicesDbProperties.DbSchema);

            b.ConfigureByConvention();

            b.Property(x => x.Channel).HasConversion<int>().IsRequired();
            b.Property(x => x.PreviousErrorCode).HasMaxLength(BranchBoxChannelHealthConsts.MaxErrorCodeLength);
            b.Property(x => x.ErrorCode).HasMaxLength(BranchBoxChannelHealthConsts.MaxErrorCodeLength);
            b.Property(x => x.ErrorSummary).HasMaxLength(BranchBoxChannelHealthConsts.MaxErrorSummaryLength);
            b.Property(x => x.CorrelationId).HasMaxLength(BranchBoxChannelHealthConsts.MaxCorrelationIdLength);

            // Budama ve okuma aynı soruyu sorar: bu kutunun bu kanalında en yeni kayıtlar.
            b.HasIndex(x => new { x.BranchBoxId, x.Channel, x.OccurredAt })
                .HasDatabaseName("IX_Devices_BranchBoxChannelHealthHistories_Box_Channel_OccurredAt");
        });

        // Yazılım rollout'u. Sürüm, plan ve denetim host'a aittir (kiracısız);
        // hedef durum kutunun kiracı/şubesine aittir.
        builder.Entity<BranchBoxRelease>(b =>
        {
            b.ToTable(DevicesDbProperties.DbTablePrefix + "BranchBoxReleases", DevicesDbProperties.DbSchema);

            b.ConfigureByConvention();

            b.Property(x => x.Version).IsRequired().HasMaxLength(BranchBoxRolloutConsts.MaxVersionLength);
            b.Property(x => x.PackageId).IsRequired().HasMaxLength(BranchBoxRolloutConsts.MaxPackageIdLength);
            b.Property(x => x.RuntimeIdentifier).IsRequired().HasMaxLength(BranchBoxRolloutConsts.MaxRuntimeIdentifierLength);
            b.Property(x => x.MinimumCurrentVersion).HasMaxLength(BranchBoxRolloutConsts.MaxVersionLength);
            b.Property(x => x.MaximumCurrentVersion).HasMaxLength(BranchBoxRolloutConsts.MaxVersionLength);
            b.Property(x => x.TargetSchemaVersion).IsRequired().HasMaxLength(BranchBoxRolloutConsts.MaxSchemaVersionLength);
            b.Property(x => x.PayloadSha256).IsRequired().HasMaxLength(64);
            b.Property(x => x.PackageSha256).IsRequired().HasMaxLength(64);
            b.Property(x => x.SigningKeyId).IsRequired().HasMaxLength(BranchBoxRolloutConsts.MaxSigningKeyIdLength);
            b.Property(x => x.MinimumSyncProtocolVersion).HasMaxLength(BranchBoxRolloutConsts.MaxVersionLength);
            b.Property(x => x.ManifestJson).IsRequired().HasMaxLength(BranchBoxRolloutConsts.MaxManifestLength);
            b.Property(x => x.BlobName).IsRequired().HasMaxLength(BranchBoxRolloutConsts.MaxBlobNameLength);
            b.Property(x => x.InstallerBlobName).HasMaxLength(BranchBoxRolloutConsts.MaxBlobNameLength);
            b.Property(x => x.Notes).HasMaxLength(BranchBoxRolloutConsts.MaxNotesLength);
            b.Property(x => x.Status).HasConversion<int>().IsRequired();

            // Sürüm kutuda release klasörünün adıdır; silinmiş kayıt dâhil tekildir ki aynı sürüm
            // numarası farklı içerikle bir daha yayınlanamasın.
            b.HasIndex(x => x.Version)
                .IsUnique()
                .HasDatabaseName("IX_Devices_BranchBoxReleases_Version");
        });

        builder.Entity<BranchBoxRolloutPlan>(b =>
        {
            b.ToTable(DevicesDbProperties.DbTablePrefix + "BranchBoxRolloutPlans", DevicesDbProperties.DbSchema);

            b.ConfigureByConvention();

            b.Property(x => x.Name).IsRequired().HasMaxLength(BranchBoxConsts.MaxNameLength);
            b.Property(x => x.TargetVersion).IsRequired().HasMaxLength(BranchBoxRolloutConsts.MaxVersionLength);
            b.Property(x => x.Status).HasConversion<int>().IsRequired();
            b.Property(x => x.CurrentRing).HasConversion<int?>();
            b.Property(x => x.HaltReason).HasMaxLength(BranchBoxRolloutConsts.MaxReasonLength);

            b.HasIndex(x => x.Status)
                .HasDatabaseName("IX_Devices_BranchBoxRolloutPlans_Status");
        });

        builder.Entity<BranchBoxDesiredState>(b =>
        {
            b.ToTable(DevicesDbProperties.DbTablePrefix + "BranchBoxDesiredStates", DevicesDbProperties.DbSchema);

            b.ConfigureByConvention();

            b.Property(x => x.TargetVersion).HasMaxLength(BranchBoxRolloutConsts.MaxVersionLength);
            b.Property(x => x.Source).HasConversion<int?>();
            b.Property(x => x.ReportedState).HasConversion<int?>();
            b.Property(x => x.ReportedErrorCode).HasMaxLength(BranchBoxRolloutConsts.MaxErrorCodeLength);

            // Kutu başına tek hedef.
            b.HasIndex(x => x.BranchBoxId)
                .IsUnique()
                .HasDatabaseName("IX_Devices_BranchBoxDesiredStates_BoxId");

            // Plan ilerlemesi ve durdurmada geri çekme bu sütunla okunur.
            b.HasIndex(x => x.RolloutPlanId)
                .HasDatabaseName("IX_Devices_BranchBoxDesiredStates_RolloutPlanId");
        });

        builder.Entity<BranchBoxRolloutAuditLog>(b =>
        {
            b.ToTable(DevicesDbProperties.DbTablePrefix + "BranchBoxRolloutAuditLogs", DevicesDbProperties.DbSchema);

            b.ConfigureByConvention();

            b.Property(x => x.Operation).HasConversion<int>().IsRequired();
            b.Property(x => x.Reason).HasMaxLength(BranchBoxRolloutConsts.MaxReasonLength);
            b.Property(x => x.Detail).HasMaxLength(BranchBoxRolloutConsts.MaxReasonLength);

            b.HasIndex(x => new { x.RolloutPlanId, x.CreationTime })
                .HasDatabaseName("IX_Devices_BranchBoxRolloutAuditLogs_PlanId_CreationTime");

            b.HasIndex(x => new { x.BranchBoxId, x.CreationTime })
                .HasDatabaseName("IX_Devices_BranchBoxRolloutAuditLogs_BoxId_CreationTime");
        });

        builder.Entity<BranchBoxLanCertificate>(b =>
        {
            b.ToTable(DevicesDbProperties.DbTablePrefix + "BranchBoxLanCertificates", DevicesDbProperties.DbSchema);

            b.ConfigureByConvention();

            b.Property(x => x.HostName).HasMaxLength(BranchBoxCertificateConsts.MaxHostNameLength).IsRequired();
            b.Property(x => x.LanAddress).HasMaxLength(BranchBoxCertificateConsts.MaxLanAddressLength);
            b.Property(x => x.PublishedLanAddress).HasMaxLength(BranchBoxCertificateConsts.MaxLanAddressLength);
            b.Property(x => x.RequestStatus).HasConversion<int?>();
            b.Property(x => x.CsrPem).HasMaxLength(BranchBoxCertificateConsts.MaxCsrLength);
            b.Property(x => x.CsrPublicKeySha256).HasMaxLength(BranchBoxCertificateConsts.MaxThumbprintLength);
            b.Property(x => x.ErrorCode).HasMaxLength(BranchBoxCertificateConsts.MaxErrorCodeLength);
            b.Property(x => x.CertificateChainPem).HasMaxLength(BranchBoxCertificateConsts.MaxCertificateChainLength);
            b.Property(x => x.CertificatePublicKeySha256).HasMaxLength(BranchBoxCertificateConsts.MaxThumbprintLength);
            b.Property(x => x.Thumbprint).HasMaxLength(BranchBoxCertificateConsts.MaxThumbprintLength);
            b.Property(x => x.ReportedThumbprint).HasMaxLength(BranchBoxCertificateConsts.MaxThumbprintLength);

            // Kutu başına tek satır.
            b.HasIndex(x => x.BranchBoxId)
                .IsUnique()
                .HasDatabaseName("IX_Devices_BranchBoxLanCertificates_BoxId");

            // Worker turu bu sütunla sırası gelenleri okur.
            b.HasIndex(x => x.NextAttemptAt)
                .HasDatabaseName("IX_Devices_BranchBoxLanCertificates_NextAttemptAt");
        });

        builder.Entity<HardwareTerminal>(b =>
        {
            b.ToTable(DevicesDbProperties.DbTablePrefix + "HardwareTerminals", DevicesDbProperties.DbSchema);

            b.ConfigureByConvention();

            b.Property(x => x.Name).IsRequired().HasMaxLength(BranchBoxConsts.MaxNameLength);

            b.HasIndex(x => x.BranchBoxId)
                .HasDatabaseName("IX_Devices_HardwareTerminals_BoxId");

            b.HasIndex(x => new { x.BranchBoxId, x.IsClockSkewed })
                .HasDatabaseName("IX_Devices_HardwareTerminals_BoxId_IsClockSkewed");
        });

        builder.Entity<Device>(b =>
        {
            b.ToTable(DevicesDbProperties.DbTablePrefix + "Devices", DevicesDbProperties.DbSchema);

            b.ConfigureByConvention();

            b.Property(x => x.Kind).HasConversion<int>().IsRequired();
            b.Property(x => x.Name).IsRequired().HasMaxLength(BranchBoxConsts.MaxNameLength);
            b.Property(x => x.DriverKey).IsRequired().HasMaxLength(BranchBoxConsts.MaxDriverKeyLength);
            b.Property(x => x.ConnectionInfo).HasMaxLength(BranchBoxConsts.MaxConnectionInfoLength);
            b.Property(x => x.LastHealthDetail).HasMaxLength(BranchBoxConsts.MaxErrorSummaryLength);

            b.HasIndex(x => x.BranchBoxId)
                .HasDatabaseName("IX_Devices_Devices_BoxId");
        });

        builder.Entity<DeviceCommand>(b =>
        {
            b.ToTable(DevicesDbProperties.DbTablePrefix + "DeviceCommands", DevicesDbProperties.DbSchema);

            b.ConfigureByConvention();

            b.Property(x => x.DeviceId).IsRequired();
            b.Property(x => x.CommandType).HasConversion<int>().IsRequired();
            b.Property(x => x.Status).HasConversion<int>().IsRequired();

            b.Property(x => x.IdempotencyKey)
                .IsRequired()
                .HasMaxLength(DeviceCommandConsts.MaxIdempotencyKeyLength);

            b.Property(x => x.Payload).IsRequired();

            b.Property(x => x.LeaseOwner).HasMaxLength(DeviceCommandConsts.MaxLeaseOwnerLength);
            b.Property(x => x.LastError).HasMaxLength(DeviceCommandConsts.MaxLastErrorLength);

            // Tekilleştirme veritabanında garanti edilir: aynı anahtarla ikinci kez sıraya alma
            // yarış durumunda bile ikinci bir iş üretemez (at-least-once + deduplication).
            b.HasIndex(x => new { x.TenantId, x.IdempotencyKey })
                .IsUnique()
                .HasFilter("[IsDeleted] = 0")
                .HasDatabaseName("IX_Devices_DeviceCommands_TenantId_IdempotencyKey");

            // Kuyruktan sıradaki işi çekme sorgusunun taradığı kolonlar.
            b.HasIndex(x => new { x.OrganizationUnitId, x.Status, x.NextAttemptAt })
                .HasDatabaseName("IX_Devices_DeviceCommands_OU_Status_NextAttemptAt");
        });
    }
}
