using System;
using System.Threading;
using System.Threading.Tasks;
using Restaurant.BranchBox.Controllers;
using Restaurant.Devices.Enums;
using Restaurant.Sync.Outbox;
using Restaurant.Sync.Runtime;
using Shouldly;
using Xunit;

namespace Restaurant.BranchBox.Tests;

public class BranchBoxStatusController_Tests
{
    private class FakeSyncCommandMetricsProvider : ISyncCommandMetricsProvider
    {
        public SyncCommandMetrics Result { get; set; } = new(0, null, 0, null, null);

        public Task<SyncCommandMetrics> GetAsync(CancellationToken cancellationToken = default)
        {
            return Task.FromResult(Result);
        }
    }

    private class FakeCatalogFreshnessProvider : ICatalogFreshnessProvider
    {
        public CatalogFreshnessDto Result { get; set; } = new();

        public Task<CatalogFreshnessDto> GetAsync()
        {
            return Task.FromResult(Result);
        }
    }

    private class FakeBranchBoxClock : IBranchBoxClock
    {
        public BranchBoxClockSnapshot Snapshot { get; set; } = new(
            BranchBoxClockStatus.Healthy,
            DateTime.UtcNow,
            DateTime.UtcNow,
            0,
            0,
            0,
            null);

        public BranchBoxClockSnapshot GetSnapshot() => Snapshot;

        public DateTime Now => Snapshot.BoxTime;

        public void Synchronize(DateTime serverTime, TimeSpan roundTrip) { }
    }

    [Fact]
    public async Task GetStatusAsync_WhenEverythingHealthy_Returns_Online_And_Zero_Pending()
    {
        var now = new DateTime(2026, 9, 9, 12, 0, 0, DateTimeKind.Utc);
        var commandMetricsProvider = new FakeSyncCommandMetricsProvider
        {
            Result = new SyncCommandMetrics(
                PendingCount: 0,
                OldestPendingAgeSeconds: null,
                DeadLetteredCount: 0,
                LastSuccessAt: now.AddMinutes(-5),
                LastError: null)
        };

        var catalogFreshnessProvider = new FakeCatalogFreshnessProvider
        {
            Result = new CatalogFreshnessDto
            {
                HasEverSynced = true,
                LastSuccessAt = now.AddMinutes(-10),
                LastAttemptAt = now.AddMinutes(-10),
                Age = TimeSpan.FromMinutes(10),
                IsStale = false,
                ConsecutiveFailureCount = 0,
                CatalogVersion = now.AddMinutes(-10)
            }
        };

        var clock = new FakeBranchBoxClock
        {
            Snapshot = new BranchBoxClockSnapshot(
                Status: BranchBoxClockStatus.Healthy,
                BoxTime: now,
                LastSynchronizedAt: now.AddMinutes(-1),
                DriftMilliseconds: 10,
                RoundTripMilliseconds: 25,
                BackwardJumpCount: 0,
                LastBackwardJumpAt: null)
        };

        var controller = new BranchBoxStatusController(
            commandMetricsProvider,
            catalogFreshnessProvider,
            clock);

        var result = await controller.GetStatusAsync();

        result.ShouldNotBeNull();
        result.IsCloudConnected.ShouldBeTrue();
        result.PendingCommandCount.ShouldBe(0);
        result.OldestPendingCommandAgeSeconds.ShouldBeNull();
        result.IsCatalogStale.ShouldBeFalse();
        result.CatalogAgeSeconds.ShouldBe(600);
        result.BoxTime.ShouldBe(now);
    }

    [Fact]
    public async Task GetStatusAsync_WhenSyncFailed_Returns_CloudDisconnected_And_Error()
    {
        var now = new DateTime(2026, 9, 9, 12, 0, 0, DateTimeKind.Utc);
        var commandMetricsProvider = new FakeSyncCommandMetricsProvider
        {
            Result = new SyncCommandMetrics(
                PendingCount: 5,
                OldestPendingAgeSeconds: 300,
                DeadLetteredCount: 0,
                LastSuccessAt: now.AddMinutes(-30),
                LastError: "Connection refused: cloud.restaurant.test")
        };

        var catalogFreshnessProvider = new FakeCatalogFreshnessProvider
        {
            Result = new CatalogFreshnessDto
            {
                HasEverSynced = true,
                LastSuccessAt = now.AddHours(-2),
                LastAttemptAt = now.AddMinutes(-1),
                Age = TimeSpan.FromHours(2),
                IsStale = false,
                ConsecutiveFailureCount = 3,
                CatalogVersion = now.AddHours(-2)
            }
        };

        var clock = new FakeBranchBoxClock
        {
            Snapshot = new BranchBoxClockSnapshot(
                Status: BranchBoxClockStatus.Warning,
                BoxTime: now,
                LastSynchronizedAt: now.AddHours(-1),
                DriftMilliseconds: 50,
                RoundTripMilliseconds: 0,
                BackwardJumpCount: 0,
                LastBackwardJumpAt: null)
        };

        var controller = new BranchBoxStatusController(
            commandMetricsProvider,
            catalogFreshnessProvider,
            clock);

        var result = await controller.GetStatusAsync();

        result.ShouldNotBeNull();
        result.IsCloudConnected.ShouldBeFalse();
        result.PendingCommandCount.ShouldBe(5);
        result.OldestPendingCommandAgeSeconds.ShouldBe(300);
        result.LastError.ShouldNotBeNull();
        result.LastError.ShouldContain("Connection refused");
    }
}
