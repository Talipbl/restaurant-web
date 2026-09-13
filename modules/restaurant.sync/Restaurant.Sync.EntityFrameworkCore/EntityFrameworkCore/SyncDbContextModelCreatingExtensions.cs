using Microsoft.EntityFrameworkCore;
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
            b.HasIndex(x => x.InboxId).IsUnique();
            b.HasOne<SyncCommandInbox>().WithMany().HasForeignKey(x => x.InboxId).OnDelete(DeleteBehavior.Restrict);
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

        // bkz. REST-319 - başlangıç paketinin manifesti. Payload BURADA DEĞİL, BlobStoring'de;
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

        // bkz. REST-322 - kiracının verdiği cutover onayı.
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

        // bkz. REST-319 - kutunun paket uygulama koşusu. Bulut veritabanında boş kalır.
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

            // Şube başına TEK durum satırı. Kutu o şubenin tek yazma otoritesi olduğu için
            // ikinci bir satır, iki farklı "elimdeki sürüm" cevabı demektir ve hangisinin
            // doğru olduğu belirsizleşir.
            b.HasIndex(x => new { x.TenantId, x.OrganizationUnitId })
                .IsUnique()
                .HasFilter("[IsDeleted] = 0")
                .HasDatabaseName("IX_Sync_CatalogSyncStates_TenantId_OrganizationUnitId");
        });

        // bkz. REST-297 - kimlik kanalının durumu; katalogla aynı şekil, ayrı satır.
        builder.Entity<IdentitySyncState>(b =>
        {
            b.ToTable(SyncDbProperties.DbTablePrefix + "IdentitySyncStates", SyncDbProperties.DbSchema);

            b.ConfigureByConvention();

            b.Property(x => x.LastError).HasMaxLength(IdentitySyncStateConsts.MaxErrorLength);

            b.HasIndex(x => new { x.TenantId, x.OrganizationUnitId })
                .IsUnique()
                .HasFilter("[IsDeleted] = 0")
                .HasDatabaseName("IX_Sync_IdentitySyncStates_TenantId_OrganizationUnitId");
        });

        // bkz. REST-326 - yapılandırma kanalının durumu; katalog/kimlikle aynı şekil, ayrı satır.
        // Tek farkı AppliedHash: bu kanal delta değil AYNA taşıdığı için "elimde ne var"
        // sorusunun cevabı bir damga değil, içeriğin özetidir.
        builder.Entity<ConfigurationSyncState>(b =>
        {
            b.ToTable(SyncDbProperties.DbTablePrefix + "ConfigurationSyncStates", SyncDbProperties.DbSchema);

            b.ConfigureByConvention();

            b.Property(x => x.LastError).HasMaxLength(ConfigurationSyncStateConsts.MaxErrorLength);
            b.Property(x => x.AppliedHash).HasMaxLength(ConfigurationSyncStateConsts.MaxHashLength);

            b.HasIndex(x => new { x.TenantId, x.OrganizationUnitId })
                .IsUnique()
                .HasFilter("[IsDeleted] = 0")
                .HasDatabaseName("IX_Sync_ConfigurationSyncStates_TenantId_OrganizationUnitId");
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
        });
    }
}
