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
    }
}
