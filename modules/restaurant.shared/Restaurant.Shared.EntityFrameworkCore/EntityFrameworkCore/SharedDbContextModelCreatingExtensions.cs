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

        builder.Entity<CashSession>(b =>
        {
            b.ToTable(SharedDbProperties.DbTablePrefix + "CashSessions", SharedDbProperties.DbSchema);

            b.ConfigureByConvention();

            b.Property(x => x.Status).HasConversion<int>();

            b.Property(x => x.OpeningFloat).HasPrecision(18, 4);
            b.Property(x => x.CountedCash).HasPrecision(18, 4);
            b.Property(x => x.ExpectedCash).HasPrecision(18, 4);
            b.Property(x => x.Difference).HasPrecision(18, 4);

            // bkz. REST-216 kabul kriteri - "aynı kasiyer için aynı anda tek açık oturum" (şube
            // başına DEĞİL - bkz. BusinessDay'in OrganizationUnitId+Status indeksiyle KARŞILAŞTIR).
            b.HasIndex(x => new { x.CashierUserId, x.Status })
                .HasDatabaseName("IX_CashSessions_CashierUserId_Status")
                .IsUnique()
                .HasFilter("[Status] = 1");

            b.HasIndex(x => new { x.OrganizationUnitId, x.Status })
                .HasDatabaseName("IX_CashSessions_OrganizationUnitId_Status");
        });

        builder.Entity<CashMovement>(b =>
        {
            b.ToTable(SharedDbProperties.DbTablePrefix + "CashMovements", SharedDbProperties.DbSchema);

            b.ConfigureByConvention();

            b.Property(x => x.Type).HasConversion<int>();
            b.Property(x => x.Amount).HasPrecision(18, 4);
            b.Property(x => x.Description).HasMaxLength(CashMovement.MaxDescriptionLength).IsRequired();

            b.HasIndex(x => x.CashSessionId)
                .HasDatabaseName("IX_CashMovements_CashSessionId");
        });
    }
}
