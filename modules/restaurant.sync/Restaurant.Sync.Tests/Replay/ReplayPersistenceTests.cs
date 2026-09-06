using System;
using System.Threading.Tasks;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Restaurant.Sync.Entities;
using Restaurant.Sync.EntityFrameworkCore;
using Shouldly;
using Xunit;

namespace Restaurant.Sync.Tests.Replay;

public class ReplayPersistenceTests
{
    [Fact]
    public async Task Domain_ve_inbox_ayni_transaction_ile_geri_alinmali()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        var options = new DbContextOptionsBuilder<ReplayDb>().UseSqlite(connection).Options;
        await using (var db = new ReplayDb(options))
        {
            await db.Database.EnsureCreatedAsync();
            await using var transaction = await db.Database.BeginTransactionAsync();
            db.Add(Inbox(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid()));
            db.Add(new SaleMarker { Id = Guid.NewGuid() });
            await db.SaveChangesAsync();
            await transaction.RollbackAsync();
        }
        await using var verify = new ReplayDb(options);
        (await verify.Set<SyncCommandInbox>().CountAsync()).ShouldBe(0);
        (await verify.Set<SaleMarker>().CountAsync()).ShouldBe(0);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Tekrar_sira_ve_komut_kimligi_veritabaninda_reddedilmeli(bool sameSequence)
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        var options = new DbContextOptionsBuilder<ReplayDb>().UseSqlite(connection).Options;
        await using var db = new ReplayDb(options);
        await db.Database.EnsureCreatedAsync();
        var tenant = Guid.NewGuid();
        var branch = Guid.NewGuid();
        var command = Guid.NewGuid();
        db.Add(Inbox(tenant, branch, command));
        await db.SaveChangesAsync();
        db.Add(Inbox(tenant, branch, sameSequence ? Guid.NewGuid() : command, sameSequence ? 1 : 2));
        await Should.ThrowAsync<DbUpdateException>(() => db.SaveChangesAsync());
    }

    private static SyncCommandInbox Inbox(Guid tenant, Guid branch, Guid command, long seq = 1)
        => new(Guid.NewGuid(), tenant, branch, Guid.NewGuid(), command, Guid.NewGuid(), seq,
            new string('B', 64), "{}", DateTime.UtcNow);

    public class SaleMarker { public Guid Id { get; set; } }
    public class ReplayDb(DbContextOptions<ReplayDb> options) : DbContext(options)
    {
        protected override void OnModelCreating(ModelBuilder builder)
        {
            builder.ConfigureSync();
            builder.Entity<SaleMarker>();
        }
    }
}
