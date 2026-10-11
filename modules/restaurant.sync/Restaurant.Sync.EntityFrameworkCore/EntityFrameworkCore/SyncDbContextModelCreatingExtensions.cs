using Microsoft.EntityFrameworkCore;
using Restaurant.Sync.ChangeFeed;
using Restaurant.Sync.Entities;
using Volo.Abp;
using Volo.Abp.EntityFrameworkCore.Modeling;

namespace Restaurant.Sync.EntityFrameworkCore;

public static class SyncDbContextModelCreatingExtensions
{
    public static void ConfigureSync(this ModelBuilder builder)
    {
        Check.NotNull(builder, nameof(builder));

        builder.Entity<SyncException>(b =>
        {
            b.ToTable(SyncDbProperties.DbTablePrefix + "Exceptions", SyncDbProperties.DbSchema);
            b.ConfigureByConvention();
            b.Property(x => x.ErrorCode).HasMaxLength(256).IsRequired();
            b.Property(x => x.Detail).HasMaxLength(SyncException.MaxDetailLength);
            b.Property(x => x.Kind).HasConversion<int>().IsRequired();
            // Komut reddinde komut başına tek kayıt; olay yolunda olay ve işaret türü başına tek kayıt.
            // Boş değerli satırlar (diğer yolun kayıtları) tekillik dışındadır.
            b.HasIndex(x => x.InboxId).IsUnique();
            b.HasIndex(x => new { x.EventInboxId, x.Kind }).IsUnique().HasFilter("[EventInboxId] IS NOT NULL");
            b.HasOne<SyncCommandInbox>().WithMany().HasForeignKey(x => x.InboxId).OnDelete(DeleteBehavior.Restrict);
            b.HasOne<SyncEventInbox>().WithMany().HasForeignKey(x => x.EventInboxId).OnDelete(DeleteBehavior.Restrict);
        });

        builder.Entity<SyncEventInbox>(b =>
        {
            b.ToTable(SyncDbProperties.DbTablePrefix + "EventInboxes", SyncDbProperties.DbSchema);
            b.ConfigureByConvention();
            b.Property(x => x.StreamId).HasMaxLength(SyncEventOutbox.MaxStreamIdLength).IsRequired();
            b.Property(x => x.EventType).HasMaxLength(SyncEventOutbox.MaxEventTypeLength).IsRequired();
            b.Property(x => x.PayloadHash).HasMaxLength(SyncEventOutbox.MaxPayloadHashLength).IsRequired();
            b.Property(x => x.BodyJson).IsRequired();
            b.Property(x => x.Status).HasConversion<int>().IsRequired();
            b.Property(x => x.ErrorCode).HasMaxLength(SyncEventInbox.MaxErrorCodeLength);

            // Olay kimliği tekildir: aynı olay ikinci kez uygulanmaz. Önce yazılır; yarışan teslim
            // bu indekse takılır.
            b.HasIndex(x => new { x.TenantId, x.EventId }).IsUnique().HasFilter(null);

            // Akış sırası şube başına; aynı sıraya iki olay yazılamaz.
            b.HasIndex(x => new { x.TenantId, x.OrganizationUnitId, x.StreamId, x.StreamSeq }).IsUnique().HasFilter(null);
        });

        builder.Entity<SyncCommandInbox>(b =>
        {
            b.ToTable(SyncDbProperties.DbTablePrefix + "CommandInboxes", SyncDbProperties.DbSchema);
            b.ConfigureByConvention();
            b.Property(x => x.EnvelopeHash).HasMaxLength(64).IsRequired();
            b.Property(x => x.PayloadJson).IsRequired();
            b.Property(x => x.ErrorCode).HasMaxLength(256);
            b.HasIndex(x => new { x.TenantId, x.OrganizationUnitId, x.Seq }).IsUnique().HasFilter(null);
            b.HasIndex(x => new { x.TenantId, x.CommandId }).IsUnique().HasFilter(null);
            b.HasIndex(x => new { x.TenantId, x.OrganizationUnitId, x.AggregateId, x.Seq });
        });

        // Başlangıç paketinin manifesti. Payload BURADA DEĞİL, BlobStoring'de;
        // satır yalnızca içerik hakkındaki iddiaları ve özetleri taşır.
        builder.Entity<BranchBootstrapPackage>(b =>
        {
            b.ToTable(SyncDbProperties.DbTablePrefix + "BootstrapPackages", SyncDbProperties.DbSchema);

            b.ConfigureByConvention();

            b.Property(x => x.Status).HasConversion<int>().IsRequired();
            b.Property(x => x.SchemaVersion).HasMaxLength(BranchBootstrapPackageConsts.MaxSchemaVersionLength).IsRequired();
            b.Property(x => x.Compression).HasMaxLength(BranchBootstrapPackageConsts.MaxCompressionLength).IsRequired();
            b.Property(x => x.FailureCode).HasMaxLength(BranchBootstrapPackageConsts.MaxFailureCodeLength);

            // "Bu kutunun indirebileceği paket hangisi" sorgusu bu indeks üzerinden çalışır.
            b.HasIndex(x => new { x.BranchBoxId, x.Status });

            b.OwnsMany(x => x.Sections, s =>
            {
                s.ToTable(SyncDbProperties.DbTablePrefix + "BootstrapPackageSections", SyncDbProperties.DbSchema);
                s.WithOwner().HasForeignKey("BranchBootstrapPackageId");
                s.Property(x => x.Name).HasMaxLength(BranchBootstrapPackageConsts.MaxSectionNameLength).IsRequired();
                s.Property(x => x.Sha256).HasMaxLength(BranchBootstrapPackageConsts.MaxHashLength).IsRequired();
                s.HasKey("BranchBootstrapPackageId", nameof(BranchBootstrapPackageSection.Name));
            });
        });

        // Kiracının verdiği cutover onayı.
        builder.Entity<BranchBoxCutoverAuthorization>(b =>
        {
            b.ToTable(SyncDbProperties.DbTablePrefix + "BranchBoxCutoverAuthorizations", SyncDbProperties.DbSchema);

            b.ConfigureByConvention();

            b.Property(x => x.RevokeReason)
                .HasMaxLength(BranchBoxCutoverAuthorizationConsts.MaxReasonLength);

            // Bir kutu için tek AÇIK onay. Filtre `ConsumedAt`/`RevokedAt` null olan satırları
            // seçiyor; nullable kolonlu unique index'te EF kendiliğinden `IS NOT NULL` filtresi
            // eklerdi ve tam da korumak istediğimiz satırlar (ikisi de null) kapsam dışı kalırdı
            // (bkz. CLAUDE.md). Bu yüzden filtreyi AÇIKÇA yazıyoruz.
            b.HasIndex(x => new { x.TenantId, x.BranchBoxId })
                .IsUnique()
                .HasFilter("[IsDeleted] = 0 AND [ConsumedAt] IS NULL AND [RevokedAt] IS NULL")
                .HasDatabaseName("IX_Sync_BranchBoxCutoverAuthorizations_TenantId_BranchBoxId_Open");

            // "Bu şubede hangi onaylar verilmiş" yönetim sorgusu.
            b.HasIndex(x => new { x.OrganizationUnitId, x.ApprovedAt })
                .HasDatabaseName("IX_Sync_BranchBoxCutoverAuthorizations_OrganizationUnitId_ApprovedAt");
        });

        // Kutunun paket uygulama koşusu. Bulut veritabanında boş kalır.
        builder.Entity<BootstrapRun>(b =>
        {
            b.ToTable(SyncDbProperties.DbTablePrefix + "BootstrapRuns", SyncDbProperties.DbSchema);

            b.ConfigureByConvention();

            b.Property(x => x.Status).HasConversion<int>().IsRequired();
            b.Property(x => x.SchemaVersion).HasMaxLength(BootstrapRunConsts.MaxSchemaVersionLength).IsRequired();
            b.Property(x => x.FailureCode).HasMaxLength(BootstrapRunConsts.MaxFailureCodeLength);

            // Aynı paket için ikinci bir koşu açılmaz; kesintiden sonra MEVCUT koşu devam eder.
            // Filtre kaldırılıyor: SQL Server unique index'te NULL'ları birbirine eşit sayar ve
            // TenantId null olan (host) satırlar da tekilliğe dâhil olmalı (bkz. CLAUDE.md).
            b.HasIndex(x => new { x.TenantId, x.PackageId }).IsUnique().HasFilter(null);

            b.OwnsMany(x => x.Checkpoints, c =>
            {
                c.ToTable(SyncDbProperties.DbTablePrefix + "BootstrapCheckpoints", SyncDbProperties.DbSchema);
                c.WithOwner().HasForeignKey("BootstrapRunId");
                c.Property(x => x.SectionName).HasMaxLength(BootstrapRunConsts.MaxSectionNameLength).IsRequired();
                c.HasKey("BootstrapRunId", nameof(BootstrapCheckpoint.SectionName));
            });
        });

        builder.Entity<CatalogSyncState>(b =>
        {
            b.ToTable(SyncDbProperties.DbTablePrefix + "CatalogSyncStates", SyncDbProperties.DbSchema);

            b.ConfigureByConvention();

            b.Property(x => x.LastError).HasMaxLength(CatalogSyncStateConsts.MaxErrorLength);
            b.Property(x => x.LastSyncedSoftwareVersion).HasMaxLength(CatalogSyncStateConsts.MaxSoftwareVersionLength);

            // Şube başına TEK durum satırı. Kutu o şubenin tek yazma otoritesi olduğu için
            // ikinci bir satır, iki farklı "elimdeki sürüm" cevabı demektir ve hangisinin
            // doğru olduğu belirsizleşir.
            b.HasIndex(x => new { x.TenantId, x.OrganizationUnitId })
                .IsUnique()
                .HasFilter("[IsDeleted] = 0")
                .HasDatabaseName("IX_Sync_CatalogSyncStates_TenantId_OrganizationUnitId");
        });

        // Kimlik kanalının durumu; katalogla aynı şekil, ayrı satır.
        builder.Entity<IdentitySyncState>(b =>
        {
            b.ToTable(SyncDbProperties.DbTablePrefix + "IdentitySyncStates", SyncDbProperties.DbSchema);

            b.ConfigureByConvention();

            b.Property(x => x.LastError).HasMaxLength(IdentitySyncStateConsts.MaxErrorLength);
            b.Property(x => x.LastSyncedSoftwareVersion).HasMaxLength(IdentitySyncStateConsts.MaxSoftwareVersionLength);

            b.HasIndex(x => new { x.TenantId, x.OrganizationUnitId })
                .IsUnique()
                .HasFilter("[IsDeleted] = 0")
                .HasDatabaseName("IX_Sync_IdentitySyncStates_TenantId_OrganizationUnitId");
        });

        // Yapılandırma kanalının durumu; katalog/kimlikle aynı şekil, ayrı satır.
        // Tek farkı AppliedHash: bu kanal delta değil AYNA taşıdığı için "elimde ne var"
        // sorusunun cevabı bir damga değil, içeriğin özetidir.
        builder.Entity<ConfigurationSyncState>(b =>
        {
            b.ToTable(SyncDbProperties.DbTablePrefix + "ConfigurationSyncStates", SyncDbProperties.DbSchema);

            b.ConfigureByConvention();

            b.Property(x => x.LastError).HasMaxLength(ConfigurationSyncStateConsts.MaxErrorLength);
            b.Property(x => x.AppliedHash).HasMaxLength(ConfigurationSyncStateConsts.MaxHashLength);
            b.Property(x => x.LastSyncedSoftwareVersion).HasMaxLength(ConfigurationSyncStateConsts.MaxSoftwareVersionLength);

            b.HasIndex(x => new { x.TenantId, x.OrganizationUnitId })
                .IsUnique()
                .HasFilter("[IsDeleted] = 0")
                .HasDatabaseName("IX_Sync_ConfigurationSyncStates_TenantId_OrganizationUnitId");
        });

        builder.Entity<BranchCommand>(b =>
        {
            b.ToTable(SyncDbProperties.DbTablePrefix + "BranchCommands", SyncDbProperties.DbSchema);
            b.ConfigureByConvention();
            b.Property(x => x.Status).HasConversion<int>().IsRequired();
            b.Property(x => x.CommandName).HasMaxLength(BranchCommands.BranchCommandConsts.MaxCommandNameLength).IsRequired();
            b.Property(x => x.IdempotencyKey).HasMaxLength(BranchCommands.BranchCommandConsts.MaxIdempotencyKeyLength).IsRequired();
            b.Property(x => x.PayloadHash).HasMaxLength(BranchCommands.BranchCommandConsts.MaxHashLength).IsRequired();
            b.Property(x => x.PayloadJson).IsRequired();
            b.Property(x => x.ExpectedVersion).HasMaxLength(128);
            b.Property(x => x.LastErrorCode).HasMaxLength(BranchCommands.BranchCommandConsts.MaxErrorCodeLength);
            b.Property(x => x.LastErrorSummary).HasMaxLength(BranchCommands.BranchCommandConsts.MaxErrorSummaryLength);
            b.HasIndex(x => new { x.TenantId, x.BoxId, x.Sequence }).IsUnique().HasFilter(null);
            b.HasIndex(x => new { x.TenantId, x.BoxId, x.IdempotencyKey }).IsUnique().HasFilter(null);
            b.HasIndex(x => new { x.TenantId, x.BoxId, x.Status, x.AvailableAt });
        });

        builder.Entity<BranchCommandInbox>(b =>
        {
            b.ToTable(SyncDbProperties.DbTablePrefix + "BranchCommandInboxes", SyncDbProperties.DbSchema);
            b.ConfigureByConvention();
            b.Property(x => x.Outcome).HasConversion<int>().IsRequired();
            b.Property(x => x.EnvelopeHash).HasMaxLength(BranchCommands.BranchCommandConsts.MaxHashLength).IsRequired();
            b.Property(x => x.ErrorCode).HasMaxLength(BranchCommands.BranchCommandConsts.MaxErrorCodeLength);
            b.Property(x => x.ErrorSummary).HasMaxLength(BranchCommands.BranchCommandConsts.MaxErrorSummaryLength);
            b.HasIndex(x => new { x.TenantId, x.BoxId, x.CommandId }).IsUnique().HasFilter(null);
            b.HasIndex(x => new { x.TenantId, x.BoxId, x.Sequence }).IsUnique().HasFilter(null);
        });

        builder.Entity<DefinitionSyncState>(b =>
        {
            b.ToTable(SyncDbProperties.DbTablePrefix + "DefinitionSyncStates", SyncDbProperties.DbSchema);
            b.ConfigureByConvention();
            b.Property(x => x.LastError).HasMaxLength(DefinitionSyncStateConsts.MaxErrorLength);
            b.Property(x => x.AppliedHash).HasMaxLength(DefinitionSyncStateConsts.MaxHashLength);
            b.Property(x => x.LastSyncedSoftwareVersion).HasMaxLength(DefinitionSyncStateConsts.MaxSoftwareVersionLength);
            b.HasIndex(x => new { x.TenantId, x.OrganizationUnitId })
                .IsUnique()
                .HasFilter("[IsDeleted] = 0")
                .HasDatabaseName("IX_Sync_DefinitionSyncStates_TenantId_OrganizationUnitId");
        });

        builder.Entity<SyncEventOutbox>(b =>
        {
            b.ToTable(SyncDbProperties.DbTablePrefix + "EventOutboxes", SyncDbProperties.DbSchema);
            b.ConfigureByConvention();
            b.Property(x => x.StreamId).HasMaxLength(SyncEventOutbox.MaxStreamIdLength).IsRequired();
            b.Property(x => x.EventType).HasMaxLength(SyncEventOutbox.MaxEventTypeLength).IsRequired();
            b.Property(x => x.PayloadHash).HasMaxLength(SyncEventOutbox.MaxPayloadHashLength).IsRequired();
            b.Property(x => x.BodyJson).IsRequired();
            b.Property(x => x.Status).HasConversion<int>().IsRequired();
            b.Property(x => x.LastError).HasMaxLength(SyncEventOutbox.MaxLastErrorLength);
            b.Property(x => x.WaitsForBranch).IsRequired();

            // Akış sırası şube başına; aynı akışa aynı sırayı iki işlem yazamaz.
            b.HasIndex(x => new { x.TenantId, x.OrganizationUnitId, x.StreamId, x.StreamSeq })
                .IsUnique()
                .HasFilter(null);

            // Gönderici her akışın gönderilmemiş en küçük sıralı olayını bu indeksle bulur.
            b.HasIndex(x => new { x.TenantId, x.OrganizationUnitId, x.Status, x.StreamId, x.StreamSeq });

            // Komut göndericisi, komutundan önce gelen gönderilmemiş olayı bu indeksle arar.
            b.HasIndex(x => new { x.TenantId, x.OrganizationUnitId, x.Status, x.BranchSeq });
        });

        builder.Entity<SyncCommand>(b =>
        {
            b.ToTable(SyncDbProperties.DbTablePrefix + "Commands", SyncDbProperties.DbSchema);

            b.ConfigureByConvention();

            b.Property(x => x.AggregateType)
                .IsRequired()
                .HasMaxLength(SyncCommandConsts.MaxAggregateTypeLength);
            b.Property(x => x.CommandName)
                .IsRequired()
                .HasMaxLength(SyncCommandConsts.MaxCommandNameLength);
            b.Property(x => x.PayloadJson).IsRequired();
            b.Property(x => x.Status).HasConversion<int>().IsRequired();
            b.Property(x => x.LeaseOwner).HasMaxLength(SyncCommandConsts.MaxLeaseOwnerLength);
            b.Property(x => x.LastError).HasMaxLength(SyncCommandConsts.MaxLastErrorLength);

            b.HasIndex(x => new { x.TenantId, x.OrganizationUnitId, x.Seq })
                .IsUnique()
                .HasFilter("[IsDeleted] = 0")
                .HasDatabaseName("IX_Sync_Commands_TenantId_OU_Seq");

            b.HasIndex(x => new { x.TenantId, x.OrganizationUnitId, x.Status, x.Seq })
                .HasDatabaseName("IX_Sync_Commands_TenantId_OU_Status_Seq");
            b.HasIndex(x => x.CausationCommandId);
        });

        builder.Entity<SyncChangeOutbox>(b =>
        {
            b.ToTable(SyncDbProperties.DbTablePrefix + "ChangeOutboxes", SyncDbProperties.DbSchema);
            b.ConfigureByConvention();
            b.Property(x => x.Channel).HasConversion<int>().IsRequired();
            b.Property(x => x.Operation).HasConversion<int>().IsRequired();
            b.Property(x => x.ProjectionKind).HasMaxLength(SyncChangeFeedConsts.MaxProjectionKindLength).IsRequired();
            b.Property(x => x.LeaseOwner).HasMaxLength(SyncChangeFeedConsts.MaxLeaseOwnerLength);
            b.HasIndex(x => new { x.ProcessedAt, x.LeaseExpiresAt, x.OccurredAt })
                .HasDatabaseName("IX_Sync_ChangeOutboxes_Pending");
            b.HasIndex(x => new { x.TenantId, x.Channel, x.ProjectionKind, x.ProjectionId });
        });

        builder.Entity<SyncChangeFeedStream>(b =>
        {
            b.ToTable(SyncDbProperties.DbTablePrefix + "ChangeFeedStreams", SyncDbProperties.DbSchema);
            b.ConfigureByConvention();
            b.Property(x => x.Channel).HasConversion<int>().IsRequired();
            b.HasIndex(x => new { x.TenantId, x.OrganizationUnitId, x.Channel })
                .IsUnique().HasFilter(null)
                .HasDatabaseName("IX_Sync_ChangeFeedStreams_TenantId_OU_Channel");
        });

        builder.Entity<SyncChangeFeedEntry>(b =>
        {
            b.ToTable(SyncDbProperties.DbTablePrefix + "ChangeFeedEntries", SyncDbProperties.DbSchema);
            b.ConfigureByConvention();
            b.Property(x => x.Channel).HasConversion<int>().IsRequired();
            b.Property(x => x.Operation).HasConversion<int>().IsRequired();
            b.Property(x => x.ProjectionKind).HasMaxLength(SyncChangeFeedConsts.MaxProjectionKindLength).IsRequired();
            b.HasIndex(x => new { x.TenantId, x.OrganizationUnitId, x.Channel, x.Sequence })
                .IsUnique().HasFilter(null)
                .HasDatabaseName("IX_Sync_ChangeFeedEntries_Stream_Sequence");
            b.HasIndex(x => new { x.OutboxId, x.OrganizationUnitId })
                .IsUnique().HasFilter(null)
                .HasDatabaseName("IX_Sync_ChangeFeedEntries_Outbox_OU");
        });

        builder.Entity<SyncChangeFeedCheckpoint>(b =>
        {
            b.ToTable(SyncDbProperties.DbTablePrefix + "ChangeFeedCheckpoints", SyncDbProperties.DbSchema);
            b.ConfigureByConvention();
            b.Property(x => x.Channel).HasConversion<int>().IsRequired();
            b.HasIndex(x => new { x.BoxId, x.Channel })
                .IsUnique().HasFilter(null)
                .HasDatabaseName("IX_Sync_ChangeFeedCheckpoints_Box_Channel");
            b.HasIndex(x => new { x.TenantId, x.OrganizationUnitId, x.Channel, x.LastAcknowledgedSequence });
        });

        builder.Entity<SyncChangeFeedInbox>(b =>
        {
            b.ToTable(SyncDbProperties.DbTablePrefix + "ChangeFeedInboxes", SyncDbProperties.DbSchema);
            b.ConfigureByConvention();
            b.Property(x => x.Channel).HasConversion<int>().IsRequired();
            b.HasIndex(x => new { x.TenantId, x.OrganizationUnitId, x.Channel, x.FeedEntryId })
                .IsUnique().HasFilter(null)
                .HasDatabaseName("IX_Sync_ChangeFeedInboxes_Entry");
            b.HasIndex(x => new { x.TenantId, x.OrganizationUnitId, x.Channel, x.Sequence });
        });
    }
}
