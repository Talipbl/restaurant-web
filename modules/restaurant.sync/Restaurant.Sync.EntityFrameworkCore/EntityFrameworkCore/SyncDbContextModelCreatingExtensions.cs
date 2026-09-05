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
    }
}
