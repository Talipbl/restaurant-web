using Microsoft.EntityFrameworkCore;
using Restaurant.Shared.EntityFrameworkCore;
using Restaurant.Sync.Entities;
using Volo.Abp.Data;

namespace Restaurant.Sync.EntityFrameworkCore;

/// <summary>
/// Production'da bu context WebDbContext tarafından [ReplaceDbContext] ile değiştirilir; ayrı
/// varlığının sebebi modülün host'a ihtiyaç duymadan (modül testlerinde) çalışabilmesi.
/// Senkron durumu şubeye ait olduğu için şube filtreli taban kullanılıyor.
/// </summary>
[ConnectionStringName(SyncDbProperties.ConnectionStringName)]
public class SyncDbContext : OrganizationUnitFilteredDbContext<SyncDbContext>, ISyncDbContext
{
    public DbSet<CatalogSyncState> CatalogSyncStates { get; set; }

    public DbSet<IdentitySyncState> IdentitySyncStates { get; set; }

    public DbSet<ConfigurationSyncState> ConfigurationSyncStates { get; set; }

    public DbSet<SyncCommand> SyncCommands { get; set; }
    public DbSet<SyncCommandInbox> SyncCommandInboxes { get; set; }
    public DbSet<SyncException> SyncExceptions { get; set; }

    public DbSet<BranchBootstrapPackage> BranchBootstrapPackages { get; set; }

    public DbSet<BranchBoxCutoverAuthorization> BranchBoxCutoverAuthorizations { get; set; }

    public DbSet<BootstrapRun> BootstrapRuns { get; set; }

    public SyncDbContext(DbContextOptions<SyncDbContext> options)
        : base(options)
    {
    }

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);

        builder.ConfigureSync();
    }
}
