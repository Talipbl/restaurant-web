using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Restaurant.Shared.Entities;
using Restaurant.Shared.MultiTenancy;
using Restaurant.Shared.Onboarding;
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

            b.Property(x => x.RecoveryReason)
                .HasMaxLength(BranchOperationStateConsts.MaxRecoveryReasonLength);

            // Donmuş şube sorguları bu indeks üzerinden çalışır.
            b.HasIndex(x => x.IsStockFrozen)
                .HasDatabaseName("IX_BranchOperationStates_IsStockFrozen");
        });

        builder.Entity<BusinessDay>(b =>
        {
            b.ToTable(SharedDbProperties.DbTablePrefix + "BusinessDays", SharedDbProperties.DbSchema);

            b.ConfigureByConvention();

            b.Property(x => x.Status).HasConversion<int>();

            // Şube başına tek açık gün olabilir; veritabanı seviyesinde de korunur.
            b.HasIndex(x => new { x.OrganizationUnitId, x.Status })
                .HasDatabaseName("IX_BusinessDays_OrganizationUnitId_Status")
                .IsUnique()
                .HasFilter("[Status] = 1");

            b.HasIndex(x => new { x.OrganizationUnitId, x.BusinessDate })
                .HasDatabaseName("IX_BusinessDays_OrganizationUnitId_BusinessDate");

            // bkz. REST-295 - "bu şubenin sahipliğindeki açık günler" sorgusu senkron tarafının
            // sık sorusudur.
            b.HasIndex(x => new { x.TenantId, x.OwnerOrganizationUnitId, x.Status })
                .HasDatabaseName("IX_BusinessDays_TenantId_OwnerOrganizationUnitId_Status");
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
            b.Property(x => x.ClosingCashAmount).HasPrecision(18, 4);
            b.Property(x => x.ClosingCardAmount).HasPrecision(18, 4);
            b.Property(x => x.ClosingMealCardAmount).HasPrecision(18, 4);
            b.Property(x => x.ClosingOtherAmount).HasPrecision(18, 4);
            b.Property(x => x.ClosingCashTipTotal).HasPrecision(18, 4);
            b.Property(x => x.ClosingCashInMovementsTotal).HasPrecision(18, 4);
            b.Property(x => x.ClosingCashOutMovementsTotal).HasPrecision(18, 4);

            // Aynı kasiyer için aynı anda tek açık oturum olabilir.
            b.HasIndex(x => new { x.CashierUserId, x.Status })
                .HasDatabaseName("IX_CashSessions_CashierUserId_Status")
                .IsUnique()
                .HasFilter("[Status] = 1");

            b.HasIndex(x => new { x.OrganizationUnitId, x.Status })
                .HasDatabaseName("IX_CashSessions_OrganizationUnitId_Status");

            // bkz. REST-295 - sahiplik bazlı filtreleme (senkron ve mutabakat).
            b.HasIndex(x => new { x.TenantId, x.OwnerOrganizationUnitId, x.Status })
                .HasDatabaseName("IX_CashSessions_TenantId_OwnerOrganizationUnitId_Status");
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

            // Sağlayıcı bağımsız olması için sütun türü belirtilmez.
            b.Property(x => x.PaymentBreakdownJson).IsRequired();
            b.Property(x => x.ServiceTypeBreakdownJson).IsRequired();
            b.Property(x => x.SalesChannelBreakdownJson).IsRequired();
            b.Property(x => x.DepartmentBreakdownJson).IsRequired();

            // Bir BusinessDay için tek rapor olabilir.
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

            // Başarısız PIN denemeleri şube, kullanıcı ve zamana göre sorgulanır.
            b.HasIndex(x => new { x.OrganizationUnitId, x.UserId, x.EventType, x.CreationTime })
                .HasDatabaseName("IX_SessionLockAuditLogs_OrganizationUnitId_UserId_EventType_CreationTime");
        });

        // bkz. REST-297 - kutuda yapılan giriş denemeleri.
        builder.Entity<BranchBoxLoginAuditLog>(b =>
        {
            b.ToTable(SharedDbProperties.DbTablePrefix + "BranchBoxLoginAuditLogs", SharedDbProperties.DbSchema);

            b.ConfigureByConvention();

            b.Property(x => x.UserName).HasMaxLength(BranchBoxLoginAuditLogConsts.MaxUserNameLength).IsRequired();
            b.Property(x => x.FailureCode).HasMaxLength(BranchBoxLoginAuditLogConsts.MaxFailureCodeLength);
            b.Property(x => x.IpAddress).HasMaxLength(BranchBoxLoginAuditLogConsts.MaxIpAddressLength);

            // Sorgular "bu şubede son X saatte kimler denedi" biçiminde; kullanıcı bilinmeyebilir,
            // bu yüzden anahtar UserId değil şube + zaman.
            b.HasIndex(x => new { x.OrganizationUnitId, x.CreationTime })
                .HasDatabaseName("IX_BranchBoxLoginAuditLogs_OrganizationUnitId_CreationTime");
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

            // Aynı hostname yalnızca bir kiracıya bağlanabilir.
            b.HasIndex(x => x.Hostname)
                .HasDatabaseName("IX_TenantDomains_Hostname")
                .IsUnique();

            b.HasIndex(x => x.TenantId)
                .HasDatabaseName("IX_TenantDomains_TenantId");
        });

        builder.Entity<TenantProfile>(b =>
        {
            b.ToTable(SharedDbProperties.DbTablePrefix + "TenantProfiles", SharedDbProperties.DbSchema);

            b.ConfigureByConvention();

            // Hesaplanmış - sütunu yoktur.
            b.Ignore(x => x.CompletionPercentage);
            b.Ignore(x => x.EffectiveBillingAddress);
            b.Ignore(x => x.IsContactComplete);
            b.Ignore(x => x.IsCompanyComplete);
            b.Ignore(x => x.IsBusinessComplete);
            b.Ignore(x => x.IsBillingComplete);

            b.Property(x => x.ContactFullName).HasMaxLength(TenantProfileConsts.MaxContactFullNameLength);
            b.Property(x => x.ContactTitle).HasMaxLength(TenantProfileConsts.MaxContactTitleLength);
            b.Property(x => x.ContactEmail).HasMaxLength(TenantProfileConsts.MaxEmailLength);
            b.Property(x => x.ContactPhone).HasMaxLength(TenantProfileConsts.MaxPhoneLength);

            b.Property(x => x.LegalName).HasMaxLength(TenantProfileConsts.MaxLegalNameLength);
            b.Property(x => x.LegalEntityType).HasConversion<int?>();
            b.Property(x => x.TaxOffice).HasMaxLength(TenantProfileConsts.MaxTaxOfficeLength);
            b.Property(x => x.TaxNumber).HasMaxLength(TenantProfileConsts.MaxTaxNumberLength);
            b.Property(x => x.MersisNo).HasMaxLength(TenantProfileConsts.MaxMersisNoLength);

            b.Property(x => x.BusinessType).HasConversion<int?>();
            b.Property(x => x.ServiceTypes).HasConversion<int>();
            b.Property(x => x.EmployeeRange).HasConversion<int?>();

            b.Property(x => x.BillingEmail).HasMaxLength(TenantProfileConsts.MaxEmailLength);
            b.Property(x => x.Website).HasMaxLength(TenantProfileConsts.MaxWebsiteLength);
            b.Property(x => x.InstagramHandle).HasMaxLength(TenantProfileConsts.MaxInstagramHandleLength);

            // Onayın sürümü ve kabul bilgileri saklanır.
            b.Property(x => x.TermsVersion).HasMaxLength(TenantProfileConsts.MaxTermsVersionLength);
            b.Property(x => x.TermsAcceptedIp).HasMaxLength(TenantProfileConsts.MaxIpAddressLength);

            // İki adres de ZORUNLU owned type'tır. Opsiyonel (nullable) yapılsaydı, tüm sütunlar
            // nullable olduğu için EF Core "satır var mı yok mu" ayrımını yapamaz ve eşleme
            // hatası verirdi; "adres yok" durumu bu yüzden Address.IsEmpty ile ifade ediliyor.
            ConfigureAddress(b.OwnsOne(x => x.BusinessAddress), "BusinessAddress");
            ConfigureAddress(b.OwnsOne(x => x.BillingAddress), "BillingAddress");

            // Kiracı başına tek profil olabilir.
            b.HasIndex(x => x.TenantId)
                .HasDatabaseName("IX_TenantProfiles_TenantId")
                .IsUnique();
        });
    }

    /// <summary>İki adresin sütun eşlemesi birebir aynı; tek yerden tanımlanıyor.</summary>
    private static void ConfigureAddress<TOwner>(
        OwnedNavigationBuilder<TOwner, Address> b,
        string columnPrefix)
        where TOwner : class
    {
        b.Property(x => x.Country)
            .HasColumnName(columnPrefix + "_Country")
            .HasMaxLength(TenantProfileConsts.MaxAddressCountryLength);

        b.Property(x => x.City)
            .HasColumnName(columnPrefix + "_City")
            .HasMaxLength(TenantProfileConsts.MaxAddressCityLength);

        b.Property(x => x.District)
            .HasColumnName(columnPrefix + "_District")
            .HasMaxLength(TenantProfileConsts.MaxAddressDistrictLength);

        b.Property(x => x.Line)
            .HasColumnName(columnPrefix + "_Line")
            .HasMaxLength(TenantProfileConsts.MaxAddressLineLength);

        b.Property(x => x.PostalCode)
            .HasColumnName(columnPrefix + "_PostalCode")
            .HasMaxLength(TenantProfileConsts.MaxAddressPostalCodeLength);
    }
}
