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






    DbSet<BranchSecuritySettings> BranchSecuritySettings { get; }

    DbSet<SessionLockAuditLog> SessionLockAuditLogs { get; }

    /// <summary>bkz. REST-297 - kutuda yapılan giriş denemeleri.</summary>
    DbSet<BranchBoxLoginAuditLog> BranchBoxLoginAuditLogs { get; }

    DbSet<UserSecurityAuditLog> UserSecurityAuditLogs { get; }

    DbSet<TenantDomain> TenantDomains { get; }

    DbSet<TenantProfile> TenantProfiles { get; }
}
