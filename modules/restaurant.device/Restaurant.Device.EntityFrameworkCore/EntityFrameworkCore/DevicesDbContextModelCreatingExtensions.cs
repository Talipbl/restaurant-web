using Microsoft.EntityFrameworkCore;
using Restaurant.Devices.ChannelHealth;
using Restaurant.Devices.Entities;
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
            b.Property(x => x.ReportedVersion).HasMaxLength(BranchBoxConsts.MaxVersionLength);
            b.Property(x => x.OperatingSystem).HasMaxLength(BranchBoxConsts.MaxOperatingSystemLength);
            b.Property(x => x.LastErrorSummary).HasMaxLength(BranchBoxConsts.MaxErrorSummaryLength);
            b.Property(x => x.RevokeReason).HasMaxLength(BranchBoxConsts.MaxReasonLength);
            b.Property(x => x.IsEmergencyRevoked).IsRequired();

            // bkz. REST-319 - maskelenmiş hata kodu; serbest metin için değil.
            b.Property(x => x.BootstrapFailureCode).HasMaxLength(BranchBoxConsts.MaxFailureCodeLength);

            // bkz. REST-320 - kutunun heartbeat ile bildirdiği aktarım ilerlemesi.
            b.Property(x => x.BootstrapRunStatus).HasConversion<int?>();
            b.Property(x => x.BootstrapRunCurrentSectionName)
                .HasMaxLength(BranchBoxConsts.MaxSectionNameLength);
            b.Property(x => x.BootstrapRunFailureCode)
                .HasMaxLength(BranchBoxConsts.MaxFailureCodeLength);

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

        // bkz. REST-321 - şubenin sahipliğini değiştiren (ya da değiştirmeye çalışan)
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

        // bkz. REST-330 - kanal bazlı sağlık projeksiyonu; kutu + kanal başına tek satır.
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
