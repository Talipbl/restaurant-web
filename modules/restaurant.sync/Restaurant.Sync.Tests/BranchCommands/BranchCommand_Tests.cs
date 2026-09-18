using Restaurant.Sync.BranchCommands;
using Restaurant.Sync.Entities;
using Shouldly;
using System;
using Volo.Abp;
using Xunit;

namespace Restaurant.Sync.Tests.BranchCommands;

public class BranchCommand_Tests
{
    [Fact]
    public void Teslim_Sonrasi_Replay_Beklemeli_ve_Tekrar_Teslim_Edilebilmelidir()
    {
        var now = DateTime.UtcNow;
        var command = CreateCommand(now);

        command.MarkDelivered(now);
        command.MarkDelivered(now.AddSeconds(1));
        command.ApplyOutcome(BranchCommandOutcome.AwaitingReplay, now.AddSeconds(2), null, null, null, null);

        command.DeliveryCount.ShouldBe(2);
        command.Status.ShouldBe(BranchCommandStatus.AwaitingReplay);
        command.IsDeliverable(now.AddSeconds(3)).ShouldBeFalse();
    }

    [Fact]
    public void Gecici_Hata_Sonraki_Deneme_Zamanina_Kadar_Teslimi_Engellemelidir()
    {
        var now = DateTime.UtcNow;
        var command = CreateCommand(now);
        var nextAttempt = now.AddMinutes(1);

        command.MarkDelivered(now);
        command.ApplyOutcome(BranchCommandOutcome.RetryableFailure, now, "network", null, nextAttempt, null);

        command.IsDeliverable(now.AddSeconds(59)).ShouldBeFalse();
        command.IsDeliverable(nextAttempt).ShouldBeTrue();
    }

    [Fact]
    public void Replay_Bekleyen_Komut_Iptal_Edilememelidir()
    {
        var now = DateTime.UtcNow;
        var command = CreateCommand(now);
        command.MarkDelivered(now);
        command.ApplyOutcome(BranchCommandOutcome.AwaitingReplay, now, null, null, null, null);

        var exception = Should.Throw<BusinessException>(() => command.Cancel(now));
        exception.Code.ShouldBe(SyncErrorCodes.BranchCommandCannotBeCancelled);
    }

    [Fact]
    public void Teslim_Edilmis_Komut_Iptal_Edilememelidir()
    {
        var now = DateTime.UtcNow;
        var command = CreateCommand(now);
        command.MarkDelivered(now);

        Should.Throw<BusinessException>(() => command.Cancel(now))
            .Code.ShouldBe(SyncErrorCodes.BranchCommandCannotBeCancelled);
    }

    [Fact]
    public void Reddedilmis_Komut_Sonradan_Tamamlanmis_Isaretlenememelidir()
    {
        var now = DateTime.UtcNow;
        var command = CreateCommand(now);
        command.MarkDelivered(now);
        command.ApplyOutcome(BranchCommandOutcome.Rejected, now, "rejected", null, null, null);

        Should.Throw<BusinessException>(() => command.ApplyOutcome(
                BranchCommandOutcome.Completed, now, null, null, null, Guid.NewGuid()))
            .Code.ShouldBe(SyncErrorCodes.BranchCommandNotDeliverable);
    }

    [Fact]
    public void Inbox_Basarili_Uygulamadan_Sonra_Replay_Beklemelidir()
    {
        var now = DateTime.UtcNow;
        var inbox = new BranchCommandInbox(Guid.NewGuid(), Guid.NewGuid(), SyncTestData.BranchId,
            Guid.NewGuid(), Guid.NewGuid(), 1, "HASH", now);

        inbox.Complete(now.AddSeconds(1), null);

        inbox.Outcome.ShouldBe(BranchCommandOutcome.AwaitingReplay);
        inbox.AttemptCount.ShouldBe(1);
    }

    [Fact]
    public void Inbox_Gecici_Hatadan_Sonra_Yalniz_Zamani_Gelince_Yeniden_Denenmelidir()
    {
        var now = DateTime.UtcNow;
        var inbox = new BranchCommandInbox(Guid.NewGuid(), Guid.NewGuid(), SyncTestData.BranchId,
            Guid.NewGuid(), Guid.NewGuid(), 1, "HASH", now);
        inbox.Fail(BranchCommandOutcome.RetryableFailure, now, "network", null, now.AddMinutes(1));

        Should.Throw<BusinessException>(() => inbox.BeginRetry(now.AddSeconds(59)))
            .Code.ShouldBe(SyncErrorCodes.BranchCommandNotDeliverable);
        inbox.BeginRetry(now.AddMinutes(1));

        inbox.Outcome.ShouldBe(BranchCommandOutcome.Executing);
        inbox.ErrorCode.ShouldBeNull();
    }

    private static BranchCommand CreateCommand(DateTime now) => new(
        Guid.NewGuid(), SyncTestData.BranchId, Guid.NewGuid(), 1,
        InventoryBranchCommandNames.CreateStockCount, BranchCommandConsts.ProtocolVersion,
        "{}", "HASH", "idem-1", Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(),
        null, now, now.AddHours(1));
}
