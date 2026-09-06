using Microsoft.EntityFrameworkCore;
using Restaurant.Sync.Entities;
using Volo.Abp.Data;
using Volo.Abp.EntityFrameworkCore;

namespace Restaurant.Sync.EntityFrameworkCore;

[ConnectionStringName(SyncDbProperties.ConnectionStringName)]
public interface ISyncDbContext : IEfCoreDbContext
{
    DbSet<CatalogSyncState> CatalogSyncStates { get; }

    DbSet<IdentitySyncState> IdentitySyncStates { get; }

    DbSet<SyncCommand> SyncCommands { get; }
    DbSet<SyncCommandInbox> SyncCommandInboxes { get; }
    DbSet<SyncException> SyncExceptions { get; }
}
