using Microsoft.EntityFrameworkCore;
using Restaurant.Shared.Entities;
using Restaurant.Shared.MultiTenancy;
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

        builder.Entity<DayEndReport>(b =>
        {
            b.ToTable(SharedDbProperties.DbTablePrefix + "DayEndReports", SharedDbProperties.DbSchema);

            b.ConfigureByConvention();

            b.Property(x => x.GrossRevenue).HasPrecision(18, 4);
            b.Property(x => x.VatAmount).HasPrecision(18, 4);
            b.Property(x => x.DiscountAmount).HasPrecision(18, 4);
            b.Property(x => x.CompAmount).HasPrecision(18, 4);
            b.Property(x => x.WasteAmount).HasPrecision(18, 4);
            b.Property(x => x.NetRevenueAfterDiscount).HasPrecision(18, 4);
            b.Property(x => x.NetRevenueExcludingVat).HasPrecision(18, 4);
            b.Property(x => x.TotalCashDifference).HasPrecision(18, 4);

            // bkz. REST-176 (StockTransferLine.SourceBatchAllocationsJson) ile AYNI gerekçe - açık bir
            // HasColumnType VERİLMEZ - "nvarchar(max)" SQL Server'a özgüdür ve SQLite (test host'u)
            // bunu "(max)" kısmında sözdizimi hatasıyla reddeder; sınırsız uzunluk için MaxLength
            // belirtmeden bırakmak her iki sağlayıcıda da doğru varsayılana (nvarchar(max) / TEXT) düşer.
            b.Property(x => x.PaymentBreakdownJson).IsRequired();
            b.Property(x => x.ServiceTypeBreakdownJson).IsRequired();
            b.Property(x => x.SalesChannelBreakdownJson).IsRequired();
            b.Property(x => x.DepartmentBreakdownJson).IsRequired();

            // bkz. REST-219 - bir BusinessDay'e en fazla BİR rapor karşılık gelir (DomainService
            // seviyesindeki kontrole ek olarak DB'de de garanti altına alınır).
            b.HasIndex(x => x.BusinessDayId)
                .HasDatabaseName("IX_DayEndReports_BusinessDayId")
                .IsUnique();

            b.HasIndex(x => new { x.OrganizationUnitId, x.BusinessDate })
                .HasDatabaseName("IX_DayEndReports_OrganizationUnitId_BusinessDate");
        });

        builder.Entity<UserPin>(b =>
        {
            b.ToTable(SharedDbProperties.DbTablePrefix + "UserPins", SharedDbProperties.DbSchema);

            b.ConfigureByConvention();

            b.Property(x => x.PinHash).IsRequired();
        });

        builder.Entity<UserSessionLock>(b =>
        {
            b.ToTable(SharedDbProperties.DbTablePrefix + "UserSessionLocks", SharedDbProperties.DbSchema);

            b.ConfigureByConvention();
        });

        builder.Entity<BranchSecuritySettings>(b =>
        {
            b.ToTable(SharedDbProperties.DbTablePrefix + "BranchSecuritySettings", SharedDbProperties.DbSchema);

            b.ConfigureByConvention();
        });

        builder.Entity<SessionLockAuditLog>(b =>
        {
            b.ToTable(SharedDbProperties.DbTablePrefix + "SessionLockAuditLogs", SharedDbProperties.DbSchema);

            b.ConfigureByConvention();

            b.Property(x => x.EventType).HasConversion<int>();
            b.Property(x => x.IpAddress).HasMaxLength(64);

            // bkz. REST-234 - "başarısız PIN denemeleri terminal bazında sorgulanabiliyor" kabul
            // kriteri; şube+kullanıcı+zaman kırılımlı sorgular bu indeksten yararlanır.
            b.HasIndex(x => new { x.OrganizationUnitId, x.UserId, x.EventType, x.CreationTime })
                .HasDatabaseName("IX_SessionLockAuditLogs_OrganizationUnitId_UserId_EventType_CreationTime");
        });

        builder.Entity<UserSecurityAuditLog>(b =>
        {
            b.ToTable(SharedDbProperties.DbTablePrefix + "UserSecurityAuditLogs", SharedDbProperties.DbSchema);

            b.ConfigureByConvention();

            b.Property(x => x.EventType).HasConversion<int>();
            b.Property(x => x.IpAddress).HasMaxLength(64);

            // "Bu kullanıcının parolası en son ne zaman, kim tarafından değiştirildi" en sık
            // sorulan sorudur - bu yüzden indeksin ilk sütunu TargetUserId (SessionLockAuditLogs'un
            // OrganizationUnit önculu indeksinden FARKLI olarak; parola olaylarının şubesi yoktur).
            b.HasIndex(x => new { x.TargetUserId, x.CreationTime })
                .HasDatabaseName("IX_UserSecurityAuditLogs_TargetUserId_CreationTime");

            // "Bu yönetici kimlerin parolasını sıfırladı" - güvenlik incelemesi sorgusu.
            b.HasIndex(x => new { x.ActorUserId, x.CreationTime })
                .HasDatabaseName("IX_UserSecurityAuditLogs_ActorUserId_CreationTime");
        });

        builder.Entity<TenantDomain>(b =>
        {
            b.ToTable(SharedDbProperties.DbTablePrefix + "TenantDomains", SharedDbProperties.DbSchema);

            b.ConfigureByConvention();

            b.Property(x => x.Hostname).HasMaxLength(TenantDomainConsts.MaxHostnameLength).IsRequired();
            b.Property(x => x.VerificationToken).HasMaxLength(64).IsRequired();
            b.Property(x => x.Status).HasConversion<int>();

            // bkz. REST-239 kabul kriteri - aynı hostname iki kiracıya bağlanamaz.
            b.HasIndex(x => x.Hostname)
                .HasDatabaseName("IX_TenantDomains_Hostname")
                .IsUnique();

            b.HasIndex(x => x.TenantId)
                .HasDatabaseName("IX_TenantDomains_TenantId");
        });
    }
}
