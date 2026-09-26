using Microsoft.Extensions.DependencyInjection;
using Restaurant.Sync.Entities;
using Restaurant.Sync.Outbox;
using Shouldly;
using Volo.Abp.Domain.Repositories;
using System;
using System.Threading.Tasks;
using Xunit;

namespace Restaurant.Sync.Tests.Outbox;

public class SyncCommandDispatchService_Tests : SyncIntegrationTestBase
{
    private readonly FakeSyncCommandClient _client;
    private readonly SyncCommandDispatchService _service;

    public SyncCommandDispatchService_Tests()
    {
        _client = GetRequiredService<FakeSyncCommandClient>();
        _service = GetRequiredService<SyncCommandDispatchService>();
        _client.Reset();
    }

    [Fact]
    public async Task Permanent_Failure_Should_Block_Later_Sequences()
    {
        await ClearCommandsAsync();
        _client.Reset();
        await InsertAsync(1);
        await InsertAsync(2);
        await InsertAsync(3);
        _client.Enqueue(SyncCommandSendResult.Success());
        _client.Enqueue(SyncCommandSendResult.PermanentFailure("invalid"));

        var result = await _service.RunOnceAsync();

        result.IsBlocked.ShouldBeTrue();
        result.SentCount.ShouldBe(1);
        _client.SentSequences.ShouldBe(new long[] { 1, 2 });

        var secondRun = await _service.RunOnceAsync();
        secondRun.IsBlocked.ShouldBeTrue();
        _client.SentSequences.ShouldBe(new long[] { 1, 2 });

        (await GetAsync(1)).Status.ShouldBe(SyncCommandStatus.Sent);
        (await GetAsync(2)).Status.ShouldBe(SyncCommandStatus.DeadLettered);
        (await GetAsync(3)).Status.ShouldBe(SyncCommandStatus.Pending);
    }

    [Fact]
    public async Task DeadLetter_Should_Be_Retried_After_Interval_And_Unblock_Queue()
    {
        await ClearCommandsAsync();
        _client.Reset();
        var failedAt = DateTime.Now.AddDays(-1);
        var deadLettered = CreateCommand(1, failedAt);
        deadLettered.Claim("worker", failedAt, TimeSpan.FromMinutes(1));
        deadLettered.FailPermanent("Shared:BusinessDay:PreviousDayNotClosed", failedAt);
        await InsertAsync(deadLettered);
        await InsertAsync(2);

        var result = await _service.RunOnceAsync();

        result.IsSuccess.ShouldBeTrue();
        _client.SentSequences.ShouldBe(new long[] { 1, 2 });
        (await GetAsync(1)).Status.ShouldBe(SyncCommandStatus.Sent);
        (await GetAsync(2)).Status.ShouldBe(SyncCommandStatus.Sent);
    }

    [Fact]
    public async Task Expired_Sending_Command_Should_Resume_After_Worker_Restart()
    {
        await ClearCommandsAsync();
        _client.Reset();
        var command = CreateCommand(10, DateTime.UtcNow.AddMinutes(-5));
        command.Claim("dead-worker", DateTime.UtcNow.AddMinutes(-5), TimeSpan.FromSeconds(1));
        await InsertAsync(command);

        var result = await _service.RunOnceAsync();

        result.IsSuccess.ShouldBeTrue();
        _client.SentSequences.ShouldBe(new long[] { 10 });
        (await GetAsync(command.Id)).Status.ShouldBe(SyncCommandStatus.Sent);
    }

    private Task InsertAsync(long seq) => InsertAsync(CreateCommand(seq, DateTime.UtcNow));

    private Task ClearCommandsAsync()
    {
        return WithUnitOfWorkAsync(async () =>
        {
            var repository = GetRequiredService<IRepository<SyncCommand, Guid>>();
            var commands = await repository.GetListAsync();
            await repository.DeleteManyAsync(commands, autoSave: true);
        });
    }

    private Task InsertAsync(SyncCommand command)
    {
        return WithUnitOfWorkAsync(async () =>
        {
            var repository = GetRequiredService<IRepository<SyncCommand, Guid>>();
            await repository.InsertAsync(command, autoSave: true);
        });
    }

    private async Task<SyncCommand> GetAsync(long seq)
    {
        SyncCommand? result = null;
        await WithUnitOfWorkAsync(async () =>
        {
            var repository = GetRequiredService<IRepository<SyncCommand, Guid>>();
            result = await repository.FirstAsync(x => x.Seq == seq);
        });
        return result!;
    }

    private async Task<SyncCommand> GetAsync(Guid id)
    {
        SyncCommand? result = null;
        await WithUnitOfWorkAsync(async () =>
        {
            var repository = GetRequiredService<IRepository<SyncCommand, Guid>>();
            result = await repository.GetAsync(id);
        });
        return result!;
    }

    private static SyncCommand CreateCommand(long seq, DateTime occurredAt) => new(
        Guid.NewGuid(),
        SyncTestData.BranchId,
        seq,
        "Order",
        Guid.NewGuid(),
        "AddPayment",
        1,
        "{}",
        occurredAt,
        null,
        null,
        null);
}
