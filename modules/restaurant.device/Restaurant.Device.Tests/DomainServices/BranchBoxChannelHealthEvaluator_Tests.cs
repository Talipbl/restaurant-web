using Restaurant.Devices.ChannelHealth;
using Restaurant.Devices.Entities;
using Shouldly;
using System;
using Xunit;

namespace Restaurant.Devices.Tests.DomainServices;

/// <summary>
/// Kanal durumunun tek tanımı. Öncelik:
/// <c>Unknown → Blocked → Failed → Stale → CatchingUp → Healthy</c>.
/// </summary>
public class BranchBoxChannelHealthEvaluator_Tests
{
    private static readonly DateTime Now = new(2026, 9, 18, 12, 0, 0, DateTimeKind.Utc);
    private static readonly TimeSpan Threshold = TimeSpan.FromMinutes(60);
    private static readonly Guid Generation = Guid.NewGuid();

    private readonly BranchBoxChannelHealthEvaluator _evaluator = new();

    [Fact]
    public void Missing_Report_Should_Be_Unknown()
    {
        Evaluate(BranchBoxChannel.Identity, health: null).State.ShouldBe(BranchBoxChannelState.Unknown);
    }

    /// <summary>Yazılım ve sertifika kanalı olmayan eski kutu: kanal tanınıyor, olgu yok.</summary>
    [Fact]
    public void Capability_Zero_Should_Be_Unknown_Even_With_Errors()
    {
        var health = Health(BranchBoxChannel.SoftwareRollout, r =>
        {
            r.CapabilityVersion = 0;
            r.ErrorCode = "x";
        });

        Evaluate(BranchBoxChannel.SoftwareRollout, health).State.ShouldBe(BranchBoxChannelState.Unknown);
    }

    [Fact]
    public void Disabled_Channel_Should_Be_Unknown_Not_Failed()
    {
        var health = Health(BranchBoxChannel.Configuration, r => r.LastSuccessAt = null);

        var evaluation = Evaluate(
            BranchBoxChannel.Configuration,
            health,
            new BranchBoxChannelTarget { Channel = BranchBoxChannel.Configuration, IsDisabled = true });

        evaluation.State.ShouldBe(BranchBoxChannelState.Unknown);
        evaluation.IsDisabled.ShouldBeTrue();
    }

    [Fact]
    public void Healthy_When_Applied_Matches_Target_And_Fresh()
    {
        var health = Health(BranchBoxChannel.Catalog, r =>
        {
            r.AppliedSequence = 42;
            r.Generation = Generation;
        });

        var evaluation = Evaluate(BranchBoxChannel.Catalog, health, FeedTarget(42));

        evaluation.State.ShouldBe(BranchBoxChannelState.Healthy);
        evaluation.SequenceLag.ShouldBe(0);
        evaluation.FullResyncRequired.ShouldBeFalse();
    }

    [Fact]
    public void Dead_Letters_Should_Block_Before_Failure()
    {
        var health = Health(BranchBoxChannel.StockCommands, r =>
        {
            r.DeadLetterCount = 1;
            r.ErrorCode = "Sync:Command:Rejected";
        });

        Evaluate(BranchBoxChannel.StockCommands, health).State.ShouldBe(BranchBoxChannelState.Blocked);
    }

    [Fact]
    public void Failure_Should_Win_Over_Staleness()
    {
        var health = Health(BranchBoxChannel.Catalog, r =>
        {
            r.ConsecutiveFailureCount = 3;
            r.AgeSeconds = (long)TimeSpan.FromDays(3).TotalSeconds;
        });

        Evaluate(BranchBoxChannel.Catalog, health).State.ShouldBe(BranchBoxChannelState.Failed);
    }

    [Fact]
    public void Behind_Target_Within_Threshold_Should_Be_Catching_Up()
    {
        var health = Health(BranchBoxChannel.Identity, r =>
        {
            r.AppliedSequence = 10;
            r.Generation = Generation;
        });

        var evaluation = Evaluate(BranchBoxChannel.Identity, health, FeedTarget(15));

        evaluation.State.ShouldBe(BranchBoxChannelState.CatchingUp);
        evaluation.SequenceLag.ShouldBe(5);
    }

    [Fact]
    public void No_Progress_Beyond_Threshold_Should_Be_Stale()
    {
        var health = Health(BranchBoxChannel.Definitions, r =>
            r.AgeSeconds = (long)(Threshold + TimeSpan.FromMinutes(1)).TotalSeconds);

        Evaluate(BranchBoxChannel.Definitions, health).State.ShouldBe(BranchBoxChannelState.Stale);
    }

    /// <summary>
    /// Kanal raporunun buluta ulaştığı an BULUT saatiyle ölçülür: kutu bu kanalı artık
    /// raporlamıyorsa (ya da tümden sustuysa) son olgular ne kadar iyi olursa olsun bayattır.
    /// </summary>
    [Fact]
    public void Delayed_Heartbeat_Should_Be_Stale_By_Server_Receive_Time()
    {
        var health = Health(BranchBoxChannel.Catalog, reportedAt: Now - Threshold - TimeSpan.FromSeconds(1));

        Evaluate(BranchBoxChannel.Catalog, health).State.ShouldBe(BranchBoxChannelState.Stale);
    }

    /// <summary>
    /// Saat sapması tek başına alarm üretmez: kutunun saati bir gün ileri/geri kaymış olabilir,
    /// ama yaş kutunun KENDİ iki okumasının farkıdır ve bulut alım zamanı tazedir.
    /// </summary>
    [Theory]
    [InlineData(-1)]
    [InlineData(1)]
    public void Box_Clock_Skew_Alone_Should_Not_Raise_Alarm(int skewDays)
    {
        var skewedNow = Now.AddDays(skewDays);
        var health = Health(BranchBoxChannel.Catalog, r =>
        {
            r.LastAttemptAt = skewedNow.AddMinutes(-1);
            r.LastSuccessAt = skewedNow.AddMinutes(-1);
            r.AgeSeconds = 60;
        });

        Evaluate(BranchBoxChannel.Catalog, health).State.ShouldBe(BranchBoxChannelState.Healthy);
    }

    [Fact]
    public void Generation_Mismatch_Should_Require_Full_Resync_And_Never_Be_Healthy()
    {
        var health = Health(BranchBoxChannel.Catalog, r =>
        {
            r.AppliedSequence = 99;
            r.Generation = Guid.NewGuid();
        });

        var evaluation = Evaluate(BranchBoxChannel.Catalog, health, FeedTarget(99));

        evaluation.FullResyncRequired.ShouldBeTrue();
        evaluation.SequenceLag.ShouldBeNull();
        evaluation.State.ShouldBe(BranchBoxChannelState.CatchingUp);
    }

    /// <summary>Sıra boşluğu: kutu akışın hâlâ tuttuğu en eski sıranın gerisinde, delta ile yetişemez.</summary>
    [Fact]
    public void Behind_Retention_Watermark_Should_Require_Full_Resync()
    {
        var health = Health(BranchBoxChannel.Identity, r =>
        {
            r.AppliedSequence = 5;
            r.Generation = Generation;
        });

        var target = FeedTarget(500);
        target.MinRetainedSequence = 100;

        Evaluate(BranchBoxChannel.Identity, health, target).FullResyncRequired.ShouldBeTrue();
    }

    [Fact]
    public void Box_Reported_Full_Resync_Should_Not_Be_Covered_By_Healthy()
    {
        var health = Health(BranchBoxChannel.BootstrapRecovery, r => r.FullResyncRequired = true);

        var evaluation = Evaluate(BranchBoxChannel.BootstrapRecovery, health);

        evaluation.FullResyncRequired.ShouldBeTrue();
        evaluation.State.ShouldBe(BranchBoxChannelState.CatchingUp);
    }

    /// <summary>Ayna kanal: hedef, bulutun kutuya SUNDUĞU özettir; kutunun uygulaması farklıysa yetişiyordur.</summary>
    [Fact]
    public void Served_Hash_Different_From_Applied_Should_Be_Catching_Up()
    {
        var health = Health(BranchBoxChannel.Configuration, r => r.AppliedVersion = "old-hash");
        health.RecordServedTarget("new-hash", Now);

        var evaluation = Evaluate(BranchBoxChannel.Configuration, health);

        evaluation.TargetVersion.ShouldBe("new-hash");
        evaluation.State.ShouldBe(BranchBoxChannelState.CatchingUp);
    }

    [Fact]
    public void Never_Succeeded_Sync_Channel_Should_Not_Be_Healthy()
    {
        var health = Health(BranchBoxChannel.Identity, r => r.LastSuccessAt = null);

        Evaluate(BranchBoxChannel.Identity, health).State.ShouldBe(BranchBoxChannelState.CatchingUp);
    }

    /// <summary>Satış olmayan gecede "son başarılı gönderim" hiç olmayabilir; boş kuyruk sağlıklıdır.</summary>
    [Fact]
    public void Idle_Command_Queue_Without_Success_Should_Be_Healthy()
    {
        var health = Health(BranchBoxChannel.StockCommands, r => r.LastSuccessAt = null);

        Evaluate(BranchBoxChannel.StockCommands, health).State.ShouldBe(BranchBoxChannelState.Healthy);
    }

    [Fact]
    public void Old_Pending_Command_Should_Be_Stale()
    {
        var health = Health(BranchBoxChannel.StockCommands, r =>
        {
            r.PendingCount = 3;
            r.OldestPendingAgeSeconds = (long)(Threshold + TimeSpan.FromMinutes(5)).TotalSeconds;
        });

        Evaluate(BranchBoxChannel.StockCommands, health).State.ShouldBe(BranchBoxChannelState.Stale);
    }

    /// <summary>İyileşme: hata raporu kalkınca kanal sağlığa döner ve etkin hata temizlenir.</summary>
    [Fact]
    public void Recovery_Should_Clear_Active_Error()
    {
        var health = Health(BranchBoxChannel.Catalog, r =>
        {
            r.ConsecutiveFailureCount = 2;
            r.ErrorCode = "BranchBox:Channel:Catalog:SyncFailed";
        });
        Evaluate(BranchBoxChannel.Catalog, health).State.ShouldBe(BranchBoxChannelState.Failed);
        health.ErrorSince.ShouldBe(Now);

        var changed = health.ApplyReport(Report(BranchBoxChannel.Catalog), Now.AddMinutes(1), out var previous);

        changed.ShouldBeTrue();
        previous.ShouldBe("BranchBox:Channel:Catalog:SyncFailed");
        health.ErrorCode.ShouldBeNull();
        health.ErrorSince.ShouldBeNull();
        Evaluate(BranchBoxChannel.Catalog, health).State.ShouldBe(BranchBoxChannelState.Healthy);
    }

    /// <summary>
    /// Kutu atladığı kayıt ve tanınmayan enum değeri taşıyan kayıt sayısını raporlar; bulut
    /// son rapordaki değeri saklar. Bu alanları bilmeyen eski kutu 0 gönderir ve sayı sıfırlanır.
    /// </summary>
    [Fact]
    public void ApplyReport_Should_Store_Skipped_And_Unknown_Enum_Counts()
    {
        var health = Health(BranchBoxChannel.Definitions, r =>
        {
            r.SkippedRecordCount = 4;
            r.UnknownEnumRecordCount = 7;
        });

        health.SkippedRecordCount.ShouldBe(4);
        health.UnknownEnumRecordCount.ShouldBe(7);

        health.ApplyReport(Report(BranchBoxChannel.Definitions), Now.AddMinutes(1), out _);

        health.SkippedRecordCount.ShouldBe(0);
        health.UnknownEnumRecordCount.ShouldBe(0);
    }

    /* ========================================
     * YARDIMCILAR
     * ======================================== */

    private BranchBoxChannelEvaluation Evaluate(
        BranchBoxChannel channel,
        BranchBoxChannelHealth? health,
        BranchBoxChannelTarget? target = null) =>
        _evaluator.Evaluate(channel, health, target, Now, Threshold);

    private static BranchBoxChannelTarget FeedTarget(long sequence) => new()
    {
        TargetSequence = sequence,
        Generation = Generation,
        MinRetainedSequence = 1
    };

    private static BranchBoxChannelHealth Health(
        BranchBoxChannel channel,
        Action<BranchBoxChannelReport>? arrange = null,
        DateTime? reportedAt = null)
    {
        var report = Report(channel);
        arrange?.Invoke(report);

        var health = new BranchBoxChannelHealth(Guid.NewGuid(), null, Guid.NewGuid(), Guid.NewGuid(), channel);
        health.ApplyReport(report, reportedAt ?? Now, out _);
        return health;
    }

    private static BranchBoxChannelReport Report(BranchBoxChannel channel) => new()
    {
        Channel = channel,
        CapabilityVersion = 1,
        LastAttemptAt = Now.AddMinutes(-1),
        LastSuccessAt = Now.AddMinutes(-1),
        AgeSeconds = 60
    };
}
