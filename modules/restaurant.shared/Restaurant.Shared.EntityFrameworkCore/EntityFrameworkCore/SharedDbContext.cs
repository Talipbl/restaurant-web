using Microsoft.EntityFrameworkCore;
using Restaurant.Shared.Entities;
using Restaurant.Shared.MultiTenancy;
using Restaurant.Shared.Onboarding;
using Volo.Abp.Data;
using Volo.Abp.Identity.EntityFrameworkCore;
using Volo.Abp.SettingManagement.EntityFrameworkCore;

namespace Restaurant.Shared.EntityFrameworkCore;

/// <summary>
/// Production'da bu context WebDbContext tarafından [ReplaceDbContext] ile değiştirilir
/// (WebDbContext kendi OnModelCreating'inde ConfigureIdentity/ConfigureSettingManagement'ı zaten
/// çağırıyor). Identity/SettingManagement şemaları burada da tanımlanıyor ki Shared modülü -
/// özellikle OrganizationUnitAppService/OrganizationUnitContextAppService, IIdentityUserRepository
/// ve ISettingManager'a bağımlı - host'a ihtiyaç duymadan (ör. modül testlerinde) bağımsız
/// çalışabilsin.
/// </summary>
[ConnectionStringName(SharedDbProperties.ConnectionStringName)]
public class SharedDbContext : OrganizationUnitFilteredDbContext<SharedDbContext>, ISharedDbContext
{
    public DbSet<BranchOperationState> BranchOperationStates { get; set; }

    public DbSet<BusinessDay> BusinessDays { get; set; }

    public DbSet<BranchDaySettings> BranchDaySettings { get; set; }

    public DbSet<CashSession> CashSessions { get; set; }

    public DbSet<CashMovement> CashMovements { get; set; }

    public DbSet<DayEndReport> DayEndReports { get; set; }

    public DbSet<UserPin> UserPins { get; set; }

    public DbSet<UserSessionLock> UserSessionLocks { get; set; }
    public DbSet<DeviceCommand> DeviceCommands { get; set; }
    public DbSet<SiteControllerBox> SiteControllerBoxes { get; set; }
    public DbSet<SiteControllerEnrollmentToken> SiteControllerEnrollmentTokens { get; set; }
    public DbSet<HardwareTerminal> HardwareTerminals { get; set; }
    public DbSet<Device> Devices { get; set; }

    public DbSet<BranchSecuritySettings> BranchSecuritySettings { get; set; }

    public DbSet<SessionLockAuditLog> SessionLockAuditLogs { get; set; }

    public DbSet<UserSecurityAuditLog> UserSecurityAuditLogs { get; set; }

    public DbSet<TenantDomain> TenantDomains { get; set; }

    public DbSet<TenantProfile> TenantProfiles { get; set; }

    public SharedDbContext(DbContextOptions<SharedDbContext> options)
        : base(options)
    {

    }

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);

        builder.ConfigureShared();
        builder.ConfigureIdentity();
        builder.ConfigureSettingManagement();
    }
}
