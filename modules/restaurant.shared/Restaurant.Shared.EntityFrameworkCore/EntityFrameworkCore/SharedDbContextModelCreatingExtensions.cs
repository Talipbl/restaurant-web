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

            // Aynı kasiyer için aynı anda tek açık oturum olabilir.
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

        builder.Entity<SiteControllerBox>(b =>
        {
            b.ToTable(SharedDbProperties.DbTablePrefix + "SiteControllerBoxes", SharedDbProperties.DbSchema);

            b.ConfigureByConvention();

            b.Property(x => x.Name).IsRequired().HasMaxLength(SiteControllerConsts.MaxNameLength);
            b.Property(x => x.Status).HasConversion<int>().IsRequired();
            b.Property(x => x.ReportedVersion).HasMaxLength(SiteControllerConsts.MaxVersionLength);
            b.Property(x => x.OperatingSystem).HasMaxLength(SiteControllerConsts.MaxOperatingSystemLength);
            b.Property(x => x.LastErrorSummary).HasMaxLength(SiteControllerConsts.MaxErrorSummaryLength);
            b.Property(x => x.RevokeReason).HasMaxLength(SiteControllerConsts.MaxReasonLength);

            // Bir şubede aynı anda tek AKTİF kutu olabilir: kutu o şubenin tek yazma otoritesidir.
            // Filtre Status'ü içerir, böylece arızalı kutu iptal edilip yenisi kurulabilir.
            b.HasIndex(x => new { x.TenantId, x.OrganizationUnitId })
                .IsUnique()
                .HasFilter("[IsDeleted] = 0 AND [Status] <> 3")
                .HasDatabaseName("IX_Shared_SiteControllerBoxes_TenantId_OrganizationUnitId_Active");
        });

        builder.Entity<SiteControllerEnrollmentToken>(b =>
        {
            b.ToTable(SharedDbProperties.DbTablePrefix + "SiteControllerEnrollmentTokens", SharedDbProperties.DbSchema);

            b.ConfigureByConvention();

            b.Property(x => x.TokenHash).IsRequired();

            b.HasIndex(x => x.SiteControllerBoxId)
                .HasDatabaseName("IX_Shared_SiteControllerEnrollmentTokens_BoxId");
        });

        builder.Entity<HardwareTerminal>(b =>
        {
            b.ToTable(SharedDbProperties.DbTablePrefix + "HardwareTerminals", SharedDbProperties.DbSchema);

            b.ConfigureByConvention();

            b.Property(x => x.Name).IsRequired().HasMaxLength(SiteControllerConsts.MaxNameLength);

            b.HasIndex(x => x.SiteControllerBoxId)
                .HasDatabaseName("IX_Shared_HardwareTerminals_BoxId");
        });

        builder.Entity<Device>(b =>
        {
            b.ToTable(SharedDbProperties.DbTablePrefix + "Devices", SharedDbProperties.DbSchema);

            b.ConfigureByConvention();

            b.Property(x => x.Kind).HasConversion<int>().IsRequired();
            b.Property(x => x.Name).IsRequired().HasMaxLength(SiteControllerConsts.MaxNameLength);
            b.Property(x => x.DriverKey).IsRequired().HasMaxLength(SiteControllerConsts.MaxDriverKeyLength);
            b.Property(x => x.ConnectionInfo).HasMaxLength(SiteControllerConsts.MaxConnectionInfoLength);
            b.Property(x => x.LastHealthDetail).HasMaxLength(SiteControllerConsts.MaxErrorSummaryLength);

            b.HasIndex(x => x.SiteControllerBoxId)
                .HasDatabaseName("IX_Shared_Devices_BoxId");
        });

        builder.Entity<DeviceCommand>(b =>
        {
            b.ToTable(SharedDbProperties.DbTablePrefix + "DeviceCommands", SharedDbProperties.DbSchema);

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
                .HasDatabaseName("IX_Shared_DeviceCommands_TenantId_IdempotencyKey");

            // Kuyruktan sıradaki işi çekme sorgusunun taradığı kolonlar.
            b.HasIndex(x => new { x.OrganizationUnitId, x.Status, x.NextAttemptAt })
                .HasDatabaseName("IX_Shared_DeviceCommands_OU_Status_NextAttemptAt");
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
