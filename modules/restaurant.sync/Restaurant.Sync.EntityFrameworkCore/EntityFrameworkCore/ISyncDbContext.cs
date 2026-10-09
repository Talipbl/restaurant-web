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

    /// <summary>Yapılandırma kanalının kutu tarafı durumu; bulutta boş kalır.</summary>
    DbSet<ConfigurationSyncState> ConfigurationSyncStates { get; }

    /// <summary>Reçete/tanım kanalının kutu tarafı durumu.</summary>
    DbSet<DefinitionSyncState> DefinitionSyncStates { get; }

    DbSet<SyncCommand> SyncCommands { get; }

    /// <summary>Kutunun buluta göndereceği olaylar; bulutta boş kalır.</summary>
    DbSet<SyncEventOutbox> SyncEventOutboxes { get; }

    /// <summary>Bulutun aldığı olaylar; kutuda boş kalır.</summary>
    DbSet<SyncEventInbox> SyncEventInboxes { get; }

    DbSet<SyncCommandInbox> SyncCommandInboxes { get; }
    DbSet<BranchCommand> BranchCommands { get; }
    DbSet<BranchCommandInbox> BranchCommandInboxes { get; }
    DbSet<SyncChangeOutbox> SyncChangeOutboxes { get; }
    DbSet<SyncChangeFeedStream> SyncChangeFeedStreams { get; }
    DbSet<SyncChangeFeedEntry> SyncChangeFeedEntries { get; }
    DbSet<SyncChangeFeedCheckpoint> SyncChangeFeedCheckpoints { get; }
    DbSet<SyncChangeFeedInbox> SyncChangeFeedInboxes { get; }
    DbSet<SyncException> SyncExceptions { get; }

    /// <summary>Üretilmiş başlangıç paketlerinin manifestleri.</summary>
    DbSet<BranchBootstrapPackage> BranchBootstrapPackages { get; }

    /// <summary>Kiracının verdiği cutover onayı.</summary>
    DbSet<BranchBoxCutoverAuthorization> BranchBoxCutoverAuthorizations { get; }

    /// <summary>Kutunun paket uygulama koşuları; bulutta boş kalır.</summary>
    DbSet<BootstrapRun> BootstrapRuns { get; }
}
