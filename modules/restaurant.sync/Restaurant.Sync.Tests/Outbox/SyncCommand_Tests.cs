using Restaurant.Sync.Entities;
using Shouldly;
using System;
using Xunit;

namespace Restaurant.Sync.Tests.Outbox;

public class SyncCommand_Tests
{
    [Fact]
    public void Transient_Failure_Should_Backoff_Then_DeadLetter()
    {
        var now = DateTime.UtcNow;
        var command = CreateCommand(now);

        command.Claim("worker", now, TimeSpan.FromMinutes(1));
        command.FailTransient(
            "network",
            now,
            maxAttempts: 2,
            TimeSpan.FromSeconds(5),
            TimeSpan.FromMinutes(1));

        command.Status.ShouldBe(SyncCommandStatus.Failed);
        command.NextAttemptAt.ShouldBe(now.AddSeconds(5));

        command.Claim("worker", now.AddSeconds(5), TimeSpan.FromMinutes(1));
        command.FailTransient(
            "network",
            now.AddSeconds(5),
            maxAttempts: 2,
            TimeSpan.FromSeconds(5),
            TimeSpan.FromMinutes(1));

        command.Status.ShouldBe(SyncCommandStatus.DeadLettered);
        command.LastError.ShouldBe("network");
    }

    [Fact]
    public void Expired_Lease_Should_Be_Claimable_After_Restart()
    {
        var now = DateTime.UtcNow;
        var command = CreateCommand(now);
        command.Claim("old-worker", now, TimeSpan.FromSeconds(1));

        command.IsClaimable(now.AddSeconds(2)).ShouldBeTrue();
        command.Claim("new-worker", now.AddSeconds(2), TimeSpan.FromMinutes(1));

        command.Status.ShouldBe(SyncCommandStatus.Sending);
        command.RetryCount.ShouldBe(2);
    }

    private static SyncCommand CreateCommand(DateTime now) => new(
        Guid.NewGuid(),
        SyncTestData.BranchId,
        1,
        "Order",
        Guid.NewGuid(),
        "AddPayment",
        1,
        "{}",
        now,
        null,
        null,
        null);
}
