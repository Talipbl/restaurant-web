using Microsoft.EntityFrameworkCore;
using Restaurant.Shared.Entities;
using Volo.Abp.EntityFrameworkCore.Modeling;
using Volo.Abp;

namespace Restaurant.Shared.EntityFrameworkCore;

public static class SharedDbContextModelCreatingExtensions
{
    public static void ConfigureShared(
        this ModelBuilder builder)
    {
        Check.NotNull(builder, nameof(builder));

        builder.Entity<BranchOperationState>(b =>
        {
            b.ToTable(SharedDbProperties.DbTablePrefix + "BranchOperationStates", SharedDbProperties.DbSchema);

            b.ConfigureByConvention();

            b.Property(x => x.FrozenReason).HasConversion<int?>();

            // "Hangi şubeler donmuş" sorgusu bu index üzerinden çalışır (bkz. REST-207 kabul kriteri).
            b.HasIndex(x => x.IsStockFrozen)
                .HasDatabaseName("IX_BranchOperationStates_IsStockFrozen");
        });

        builder.Entity<BusinessDay>(b =>
        {
            b.ToTable(SharedDbProperties.DbTablePrefix + "BusinessDays", SharedDbProperties.DbSchema);

            b.ConfigureByConvention();

            b.Property(x => x.Status).HasConversion<int>();

            // bkz. REST-215 - şube başına en fazla BİR Status=Open satırı olabilir; DomainService
            // seviyesindeki kontrole (BusinessDayManager.OpenDayAsync) ek olarak DB tarafında da
            // yarış koşullarına karşı korunur (filtreli benzersiz indeks - yalnızca Open satırları kapsar).
            b.HasIndex(x => new { x.OrganizationUnitId, x.Status })
                .HasDatabaseName("IX_BusinessDays_OrganizationUnitId_Status")
                .IsUnique()
                .HasFilter("[Status] = 1");

            b.HasIndex(x => new { x.OrganizationUnitId, x.BusinessDate })
                .HasDatabaseName("IX_BusinessDays_OrganizationUnitId_BusinessDate");
        });

        builder.Entity<BranchDaySettings>(b =>
        {
            b.ToTable(SharedDbProperties.DbTablePrefix + "BranchDaySettings", SharedDbProperties.DbSchema);

            b.ConfigureByConvention();
        });
    }
}
