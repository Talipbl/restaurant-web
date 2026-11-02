using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Restaurant.Devices.Entities;
using Restaurant.Products.Entities;
using Restaurant.Products.EntityFrameworkCore;
using Restaurant.Sync.Application.ChangeFeed;
using Restaurant.Sync.ChangeFeed;
using Restaurant.Sync.Entities;
using Restaurant.Sync.EntityFrameworkCore.ChangeFeed;
using Restaurant.Sync.Runtime;
using Restaurant.Sync.Tests.Bootstrap;
using Shouldly;
using Volo.Abp.Domain.Repositories;
using Xunit;

namespace Restaurant.Sync.Tests.ChangeFeed;

public class SyncChangeFeed_Tests : SyncIntegrationTestBase
{
    private readonly IRepository<BranchBox, Guid> _boxes;
    private readonly IRepository<SyncChangeOutbox, Guid> _outboxes;
    private readonly IRepository<SyncChangeFeedStream, Guid> _streams;
    private readonly IRepository<SyncChangeFeedEntry, Guid> _entries;
    private readonly IRepository<SyncChangeFeedCheckpoint, Guid> _checkpoints;
    private readonly SyncChangeFeedProjector _projector;
    private readonly SyncChangeFeedReader _reader;
    private readonly SyncChangeFeedRetentionService _retention;
    private readonly CatalogSyncService _catalogSyncService;
    private readonly FakeCatalogSyncClient _catalogClient;
    private readonly FakeBranchBoxIdentityStore _identityStore;

    public SyncChangeFeed_Tests()
    {
        _boxes = GetRequiredService<IRepository<BranchBox, Guid>>();
        _outboxes = GetRequiredService<IRepository<SyncChangeOutbox, Guid>>();
        _streams = GetRequiredService<IRepository<SyncChangeFeedStream, Guid>>();
        _entries = GetRequiredService<IRepository<SyncChangeFeedEntry, Guid>>();
        _checkpoints = GetRequiredService<IRepository<SyncChangeFeedCheckpoint, Guid>>();
        _projector = GetRequiredService<SyncChangeFeedProjector>();
        _reader = GetRequiredService<SyncChangeFeedReader>();
        _retention = GetRequiredService<SyncChangeFeedRetentionService>();
        _catalogSyncService = GetRequiredService<CatalogSyncService>();
        _catalogClient = GetRequiredService<FakeCatalogSyncClient>();
        _identityStore = GetRequiredService<FakeBranchBoxIdentityStore>();
    }

    [Fact]
    public async Task Projector_should_assign_monotonic_sequence_and_reader_should_acknowledge_cursor()
    {
        var boxId = Guid.NewGuid();
        var firstOutboxId = Guid.NewGuid();
        var secondOutboxId = Guid.NewGuid();

        await WithUnitOfWorkAsync(async () =>
        {
            await _boxes.InsertAsync(new BranchBox(boxId, SyncTestData.BranchId, "Feed kutusu"));
            await _outboxes.InsertAsync(new SyncChangeOutbox(firstOutboxId, null,
                SyncChangeFeedChannel.Catalog, SyncChangeFeedProjectionKinds.Product,
                Guid.NewGuid(), SyncChangeFeedOperation.Upsert, DateTime.UtcNow.AddSeconds(-1)));
            await _outboxes.InsertAsync(new SyncChangeOutbox(secondOutboxId, null,
                SyncChangeFeedChannel.Catalog, SyncChangeFeedProjectionKinds.Product,
                Guid.NewGuid(), SyncChangeFeedOperation.Delete, DateTime.UtcNow));
        });

        (await _projector.ProcessBatchAsync()).ShouldBe(2);

        Guid generation = default;
        await WithUnitOfWorkAsync(async () =>
        {
            var stream = await _streams.SingleAsync(x =>
                x.OrganizationUnitId == SyncTestData.BranchId &&
                x.Channel == SyncChangeFeedChannel.Catalog);
            generation = stream.Generation;
            stream.LastSequence.ShouldBe(2);

            var sequences = await (await _entries.GetQueryableAsync())
                .OrderBy(x => x.Sequence)
                .Select(x => x.Sequence)
                .ToListAsync();
            sequences.ShouldBe(new long[] { 1, 2 });
        });

        await WithUnitOfWorkAsync(async () =>
        {
            var page = await _reader.ReadAsync(null, SyncTestData.BranchId, boxId,
                SyncChangeFeedChannel.Catalog, generation, 0);

            page.IsFullSnapshot.ShouldBeFalse();
            page.Entries.Select(x => x.Sequence).ShouldBe(new long[] { 1, 2 });
        });

        await WithUnitOfWorkAsync(async () =>
        {
            var checkpoint = await _checkpoints.SingleAsync(x =>
                x.BoxId == boxId && x.Channel == SyncChangeFeedChannel.Catalog);
            checkpoint.LastAcknowledgedSequence.ShouldBe(0);
        });
    }

    [Fact]
    public async Task Reader_should_require_full_snapshot_for_cursor_ahead_of_server()
    {
        var boxId = Guid.NewGuid();
        var generation = Guid.NewGuid();

        await WithUnitOfWorkAsync(() => _streams.InsertAsync(new SyncChangeFeedStream(
            Guid.NewGuid(), null, SyncTestData.BranchId, SyncChangeFeedChannel.Identity, generation)));

        await WithUnitOfWorkAsync(async () =>
        {
            var page = await _reader.ReadAsync(null, SyncTestData.BranchId, boxId,
                SyncChangeFeedChannel.Identity, generation, 10);

            page.ResetRequired.ShouldBeTrue();
            page.IsFullSnapshot.ShouldBeTrue();
        });

        await WithUnitOfWorkAsync(async () =>
            (await _checkpoints.GetCountAsync()).ShouldBe(0));
    }

    [Fact]
    public async Task Retention_should_delete_only_old_acknowledged_feed_and_processed_outbox()
    {
        var now = DateTime.UtcNow;
        var old = now.AddDays(-31);
        var boxId = Guid.NewGuid();
        var streamId = Guid.NewGuid();
        var entryId = Guid.NewGuid();
        var outboxId = Guid.NewGuid();
        var generation = Guid.NewGuid();

        await WithUnitOfWorkAsync(async () =>
        {
            var box = new BranchBox(boxId, SyncTestData.BranchId, "Aktif retention kutusu");
            box.CompleteEnrollment("HASH", now);
            ActivateBoxForTest(box, now);
            box.RecordHeartbeat(now, null, null, 0, 0, null, null, null, null, null, false, 0);
            await _boxes.InsertAsync(box);

            var stream = new SyncChangeFeedStream(streamId, null, SyncTestData.BranchId,
                SyncChangeFeedChannel.Catalog, generation);
            var sequence = stream.NextSequence();
            await _streams.InsertAsync(stream);
            await _entries.InsertAsync(new SyncChangeFeedEntry(entryId, null,
                SyncTestData.BranchId, SyncChangeFeedChannel.Catalog, sequence, outboxId,
                SyncChangeFeedProjectionKinds.Product, Guid.NewGuid(),
                SyncChangeFeedOperation.Upsert, old));

            var checkpoint = new SyncChangeFeedCheckpoint(Guid.NewGuid(), null,
                SyncTestData.BranchId, boxId, SyncChangeFeedChannel.Catalog, generation, now);
            checkpoint.Acknowledge(generation, sequence, now);
            await _checkpoints.InsertAsync(checkpoint);

            var outbox = new SyncChangeOutbox(outboxId, null, SyncChangeFeedChannel.Catalog,
                SyncChangeFeedProjectionKinds.Product, Guid.NewGuid(),
                SyncChangeFeedOperation.Upsert, old);
            outbox.MarkProcessed(old);
            await _outboxes.InsertAsync(outbox);
        });

        (await _retention.RunAsync()).ShouldBe(2);

        await WithUnitOfWorkAsync(async () =>
        {
            (await _entries.FindAsync(entryId)).ShouldBeNull();
            (await _outboxes.FindAsync(outboxId)).ShouldBeNull();
            (await _streams.GetAsync(streamId)).MinRetainedSequence.ShouldBe(2);
        });
    }

    [Fact]
    public void Outbox_and_wire_envelope_must_not_have_payload_or_pin_material()
    {
        var forbiddenNames = new[] { "Payload", "Pin", "PinHash", "Credential" };

        typeof(SyncChangeOutbox).GetProperties()
            .Select(x => x.Name)
            .ShouldNotContain(name => forbiddenNames.Any(forbidden =>
                name.Contains(forbidden, StringComparison.OrdinalIgnoreCase)));
        typeof(Dtos.SyncChangeFeedEnvelopeDto).GetProperties()
            .Select(x => x.Name)
            .ShouldNotContain(name => forbiddenNames.Any(forbidden =>
                name.Contains(forbidden, StringComparison.OrdinalIgnoreCase)));
    }

    [Fact]
    public void Capture_classifier_should_map_direct_product_repository_write()
    {
        var options = new DbContextOptionsBuilder<ProductDbContext>()
            .UseSqlite("Data Source=:memory:")
            .Options;
        using var db = new ProductDbContext(options);
        var product = new Product(Guid.NewGuid(), "Ürün", "URN", Guid.NewGuid())
        {
            TenantId = Guid.NewGuid()
        };
        var entry = db.Entry(product);
        entry.State = EntityState.Added;

        SyncChangeOutboxCaptureInterceptor.TryMap(entry, out var capture).ShouldBeTrue();
        capture.Channel.ShouldBe(SyncChangeFeedChannel.Catalog);
        capture.ProjectionKind.ShouldBe(SyncChangeFeedProjectionKinds.Product);
        capture.ProjectionId.ShouldBe(product.Id);
    }

    [Fact]
    public async Task Business_write_and_captured_outbox_should_commit_or_rollback_together()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        var options = new DbContextOptionsBuilder<CaptureDbContext>()
            .UseSqlite(connection)
            .AddInterceptors(new SyncChangeOutboxCaptureInterceptor())
            .Options;

        await using (var db = new CaptureDbContext(options))
        {
            await db.Database.EnsureCreatedAsync();
            db.Products.Add(NewProduct("TEK-KOD"));
            await db.SaveChangesAsync();
        }

        await using (var db = new CaptureDbContext(options))
        {
            db.Products.Add(NewProduct("TEK-KOD"));
            await Should.ThrowAsync<DbUpdateException>(() => db.SaveChangesAsync());
        }

        await using (var db = new CaptureDbContext(options))
        {
            (await db.Products.CountAsync()).ShouldBe(1);
            var outboxes = await db.Outboxes.ToListAsync();
            outboxes.Count.ShouldBe(1);
            outboxes[0].Channel.ShouldBe(SyncChangeFeedChannel.Catalog);
            outboxes[0].ProjectionKind.ShouldBe(SyncChangeFeedProjectionKinds.Product);
        }
    }

    [Fact]
    public void Backfill_id_should_be_deterministic_and_channel_specific()
    {
        var tenantId = Guid.NewGuid();

        var first = SyncChangeFeedBackfillContributor.CreateDeterministicId(
            tenantId, SyncChangeFeedChannel.Catalog);
        var repeated = SyncChangeFeedBackfillContributor.CreateDeterministicId(
            tenantId, SyncChangeFeedChannel.Catalog);
        var identity = SyncChangeFeedBackfillContributor.CreateDeterministicId(
            tenantId, SyncChangeFeedChannel.Identity);

        first.ShouldBe(repeated);
        first.ShouldNotBe(identity);
    }

    private static Product NewProduct(string code) => new(
        Guid.NewGuid(), "Transactional ürün", code, Guid.NewGuid())
    {
        TenantId = Guid.NewGuid()
    };

    private sealed class CaptureDbContext : DbContext
    {
        public DbSet<Product> Products => Set<Product>();
        public DbSet<SyncChangeOutbox> Outboxes => Set<SyncChangeOutbox>();

        public CaptureDbContext(DbContextOptions<CaptureDbContext> options) : base(options)
        {
        }

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            modelBuilder.Entity<Product>(builder =>
            {
                builder.HasKey(x => x.Id);
                builder.HasIndex(x => x.Code).IsUnique();
                builder.Ignore(x => x.ExtraProperties);
                builder.Ignore(x => x.Variants);
            });
            modelBuilder.Entity<SyncChangeOutbox>(builder =>
            {
                builder.HasKey(x => x.Id);
                builder.Ignore(x => x.ExtraProperties);
            });
        }
    }

    [Fact]
    public async Task BranchBox_should_persist_inbox_and_ignore_replayed_page()
    {
        var boxId = Guid.NewGuid();
        var generation = Guid.NewGuid();
        var entryId = Guid.NewGuid();
        var page = new Dtos.CatalogSnapshotDto
        {
            Accepted = true,
            UsesChangeFeed = true,
            IsFullSnapshot = true,
            FeedGeneration = generation,
            FromSequence = 1,
            ToSequence = 1,
            Version = DateTime.UtcNow,
            ServerTime = DateTime.UtcNow,
            Changes =
            {
                new Dtos.SyncChangeFeedEnvelopeDto
                {
                    Id = entryId,
                    Sequence = 1,
                    ProjectionKind = SyncChangeFeedProjectionKinds.Product,
                    ProjectionId = Guid.NewGuid(),
                    Operation = SyncChangeFeedOperation.Upsert,
                    OccurredAt = DateTime.UtcNow
                }
            }
        };

        _identityStore.Provision(boxId, SyncTestData.BranchId);
        _catalogClient.Reset();
        _catalogClient.EnqueuePage(page);

        (await _catalogSyncService.RunOnceAsync()).IsSuccess.ShouldBeTrue();

        await WithUnitOfWorkAsync(async () =>
        {
            var inbox = await GetRequiredService<IRepository<SyncChangeFeedInbox, Guid>>()
                .GetListAsync();
            inbox.Count.ShouldBe(1);
            inbox[0].FeedEntryId.ShouldBe(entryId);

            var state = await GetRequiredService<IRepository<CatalogSyncState, Guid>>()
                .SingleAsync(x => x.OrganizationUnitId == SyncTestData.BranchId);
            state.FeedGeneration.ShouldBe(generation);
            state.LastAppliedSequence.ShouldBe(1);
        });

        _catalogClient.EnqueuePage(page);
        var replay = await _catalogSyncService.RunOnceAsync();
        replay.IsSuccess.ShouldBeTrue();
        replay.AppliedRecordCount.ShouldBe(0);

        await WithUnitOfWorkAsync(async () =>
            (await GetRequiredService<IRepository<SyncChangeFeedInbox, Guid>>()
                .GetCountAsync()).ShouldBe(1));
    }
}
