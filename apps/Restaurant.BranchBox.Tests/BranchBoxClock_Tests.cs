using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Restaurant.BranchBox.Clock;
using Restaurant.BranchBox.Cloud;
using Restaurant.Devices.Enums;
using Shouldly;
using Xunit;

namespace Restaurant.BranchBox.Tests;

public sealed class BranchBoxClock_Tests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "restaurant-clock-tests", Guid.NewGuid().ToString("N"));

    [Fact]
    public void Saat_otoritesi_varsayilan_kapali_olmali()
    {
        new BranchBoxClockOptions().Enabled.ShouldBeFalse();
    }

    [Fact]
    public void Bulut_senkronu_yarim_gidis_donus_suresini_hesaba_katmali()
    {
        var time = new ManualTimeProvider(new DateTimeOffset(2026, 9, 6, 12, 0, 0, TimeSpan.Zero));
        var clock = CreateClock(time, enabled: true);

        clock.Synchronize(new DateTime(2026, 9, 6, 12, 0, 10, DateTimeKind.Utc), TimeSpan.FromSeconds(2));

        clock.Now.ShouldBe(new DateTime(2026, 9, 6, 12, 0, 11, DateTimeKind.Utc));
        clock.GetSnapshot().Status.ShouldBe(BranchBoxClockStatus.Healthy);
    }

    [Fact]
    public void Duvar_saati_geri_alinsa_bile_kutu_zamani_geri_gitmemeli()
    {
        var time = new ManualTimeProvider(new DateTimeOffset(2026, 9, 6, 12, 0, 0, TimeSpan.Zero));
        var clock = CreateClock(time, enabled: true);
        clock.Synchronize(time.GetUtcNow().UtcDateTime, TimeSpan.Zero);
        time.Advance(TimeSpan.FromMinutes(1));
        var before = clock.Now;

        time.SetUtcNow(time.GetUtcNow().AddHours(-1));
        var after = clock.Now;

        after.ShouldBeGreaterThanOrEqualTo(before);
        clock.GetSnapshot().BackwardJumpCount.ShouldBeGreaterThan(0);
        clock.GetSnapshot().Status.ShouldBe(BranchBoxClockStatus.Warning);
    }

    public void Dispose()
    {
        if (Directory.Exists(_directory)) Directory.Delete(_directory, recursive: true);
    }

    private BranchBoxClock CreateClock(TimeProvider timeProvider, bool enabled)
    {
        var paths = new BranchBoxPaths(Options.Create(new BranchBoxCloudAgentOptions { IdentityDirectory = _directory }));
        return new BranchBoxClock(
            timeProvider,
            Options.Create(new BranchBoxClockOptions { Enabled = enabled }),
            paths,
            NullLogger<BranchBoxClock>.Instance);
    }

    private sealed class ManualTimeProvider(DateTimeOffset now) : TimeProvider
    {
        private DateTimeOffset _now = now;
        private long _timestamp;

        public override DateTimeOffset GetUtcNow() => _now;
        public override long GetTimestamp() => _timestamp;
        public override long TimestampFrequency => TimeSpan.TicksPerSecond;

        public void Advance(TimeSpan amount)
        {
            _now += amount;
            _timestamp += amount.Ticks;
        }

        public void SetUtcNow(DateTimeOffset value) => _now = value;
    }
}
