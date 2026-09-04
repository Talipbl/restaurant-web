using Microsoft.EntityFrameworkCore;
using Restaurant.Shared.Entities;
using Restaurant.Shared.MultiTenancy;
using Restaurant.Shared.Onboarding;
using Volo.Abp.Data;
using Volo.Abp.EntityFrameworkCore;

namespace Restaurant.Shared.EntityFrameworkCore;

[ConnectionStringName(SharedDbProperties.ConnectionStringName)]
public interface ISharedDbContext : IEfCoreDbContext
{
    DbSet<BranchOperationState> BranchOperationStates { get; }

    DbSet<BusinessDay> BusinessDays { get; }

    DbSet<BranchDaySettings> BranchDaySettings { get; }

    DbSet<CashSession> CashSessions { get; }

    DbSet<CashMovement> CashMovements { get; }

    DbSet<DayEndReport> DayEndReports { get; }

    DbSet<UserPin> UserPins { get; }

    DbSet<UserSessionLock> UserSessionLocks { get; }

    DbSet<DeviceCommand> DeviceCommands { get; }

    DbSet<SiteControllerBox> SiteControllerBoxes { get; }

    DbSet<SiteControllerEnrollmentToken> SiteControllerEnrollmentTokens { get; }

    DbSet<HardwareTerminal> HardwareTerminals { get; }

    DbSet<Device> Devices { get; }

    DbSet<BranchSecuritySettings> BranchSecuritySettings { get; }

    DbSet<SessionLockAuditLog> SessionLockAuditLogs { get; }

    DbSet<UserSecurityAuditLog> UserSecurityAuditLogs { get; }

    DbSet<TenantDomain> TenantDomains { get; }

    DbSet<TenantProfile> TenantProfiles { get; }
}
