using Microsoft.EntityFrameworkCore;
using Restaurant.Shared.Entities;
using Volo.Abp.Data;
using Volo.Abp.EntityFrameworkCore;

namespace Restaurant.Shared.EntityFrameworkCore;

[ConnectionStringName(SharedDbProperties.ConnectionStringName)]
public interface ISharedDbContext : IEfCoreDbContext
{
    DbSet<BranchOperationState> BranchOperationStates { get; }

    DbSet<BusinessDay> BusinessDays { get; }

    DbSet<BranchDaySettings> BranchDaySettings { get; }
}
