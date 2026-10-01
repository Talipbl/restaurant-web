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

    /// <summary>bkz. REST-326 - yapılandırma kanalının kutu tarafı durumu; bulutta boş kalır.</summary>
    DbSet<ConfigurationSyncState> ConfigurationSyncStates { get; }

    /// <summary>bkz. REST-327 - reçete/tanım kanalının kutu tarafı durumu.</summary>
    DbSet<DefinitionSyncState> DefinitionSyncStates { get; }

    DbSet<SyncCommand> SyncCommands { get; }
    DbSet<SyncCommandInbox> SyncCommandInboxes { get; }
    DbSet<BranchCommand> BranchCommands { get; }
    DbSet<BranchCommandInbox> BranchCommandInboxes { get; }
    DbSet<SyncChangeOutbox> SyncChangeOutboxes { get; }
    DbSet<SyncChangeFeedStream> SyncChangeFeedStreams { get; }
    DbSet<SyncChangeFeedEntry> SyncChangeFeedEntries { get; }
    DbSet<SyncChangeFeedCheckpoint> SyncChangeFeedCheckpoints { get; }
    DbSet<SyncChangeFeedInbox> SyncChangeFeedInboxes { get; }
    DbSet<SyncException> SyncExceptions { get; }

    /// <summary>bkz. REST-319 - üretilmiş başlangıç paketlerinin manifestleri.</summary>
    DbSet<BranchBootstrapPackage> BranchBootstrapPackages { get; }

    /// <summary>bkz. REST-322 - kiracının verdiği cutover onayı.</summary>
    DbSet<BranchBoxCutoverAuthorization> BranchBoxCutoverAuthorizations { get; }

    /// <summary>bkz. REST-319 - kutunun paket uygulama koşuları; bulutta boş kalır.</summary>
    DbSet<BootstrapRun> BootstrapRuns { get; }
}
