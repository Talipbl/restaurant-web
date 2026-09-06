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
