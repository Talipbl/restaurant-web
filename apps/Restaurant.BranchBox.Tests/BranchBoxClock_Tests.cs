using System.Runtime.Versioning;
using System.Security.AccessControl;
using System.Security.Principal;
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

    [Fact]
    public void Updater_state_dizini_yazilamazken_saat_durumu_yeniden_baslatmada_korunmali()
    {
        if (!OperatingSystem.IsWindows()) return;

        // Kurulum yerleşimi: kutu LocalService olarak çalışır, updater'ın state/ dizinine yazamaz
        // (install-service.ps1 yalnız data/identity/logs'a Modify verir).
        var updaterState = Directory.CreateDirectory(Path.Combine(_directory, "state"));
        DenyFileCreation(updaterState);
        var time = new ManualTimeProvider(new DateTimeOffset(2026, 9, 6, 12, 0, 0, TimeSpan.Zero));
        var synchronizedAt = new DateTime(2026, 9, 6, 12, 30, 0, DateTimeKind.Utc);
        CreateClock(time, enabled: true, installRoot: _directory).Synchronize(synchronizedAt, TimeSpan.Zero);

        var restarted = CreateClock(time, enabled: true, installRoot: _directory);

        var snapshot = restarted.GetSnapshot();
        snapshot.LastSynchronizedAt.ShouldBe(synchronizedAt);
        snapshot.BoxTime.ShouldBeGreaterThanOrEqualTo(synchronizedAt);
    }

    [Fact]
    public void Eski_state_konumundaki_saat_durumu_bir_kez_okunup_data_altina_tasinmali()
    {
        var legacyPath = Path.Combine(_directory, "state", "clock-state.json");
        Directory.CreateDirectory(Path.GetDirectoryName(legacyPath)!);
        File.WriteAllText(legacyPath, """
            {
              "lastIssuedUtc": "2026-09-06T12:30:00Z",
              "lastSynchronizedAt": "2026-09-06T12:30:00Z",
              "driftMilliseconds": 40,
              "roundTripMilliseconds": 120,
              "backwardJumpCount": 2,
              "lastBackwardJumpAt": "2026-09-05T08:00:00Z"
            }
            """);
        var time = new ManualTimeProvider(new DateTimeOffset(2026, 9, 6, 12, 0, 0, TimeSpan.Zero));

        var snapshot = CreateClock(time, enabled: true, installRoot: _directory).GetSnapshot();

        snapshot.LastSynchronizedAt.ShouldBe(new DateTime(2026, 9, 6, 12, 30, 0, DateTimeKind.Utc));
        snapshot.BoxTime.ShouldBeGreaterThanOrEqualTo(new DateTime(2026, 9, 6, 12, 30, 0, DateTimeKind.Utc));
        snapshot.BackwardJumpCount.ShouldBeGreaterThanOrEqualTo(2);
        File.Exists(Path.Combine(_directory, "data", "state", "clock-state.json")).ShouldBeTrue();

        // Taşıma sonrası eski dosya artık okunmaz: yeni konum kaynak kabul edilir.
        File.WriteAllText(legacyPath, """{ "lastIssuedUtc": "2030-01-01T00:00:00Z", "backwardJumpCount": 99 }""");
        CreateClock(time, enabled: true, installRoot: _directory).GetSnapshot().BackwardJumpCount.ShouldBeLessThan(99);
    }

    [Fact]
    public void Kurulumda_saat_durumu_servisin_yazabildigi_data_altinda_olmali()
    {
        var paths = new BranchBoxPaths(Options.Create(new BranchBoxCloudAgentOptions()), _directory);

        paths.StateDirectory.ShouldBe(Path.Combine(Path.GetFullPath(_directory), "data", "state"));
        paths.ClockStatePath.ShouldStartWith(Path.Combine(Path.GetFullPath(_directory), "data") + Path.DirectorySeparatorChar);
    }

    public void Dispose()
    {
        if (!Directory.Exists(_directory)) return;
        if (OperatingSystem.IsWindows()) AllowFileCreation(new DirectoryInfo(Path.Combine(_directory, "state")));
        Directory.Delete(_directory, recursive: true);
    }

    private BranchBoxClock CreateClock(TimeProvider timeProvider, bool enabled, string? installRoot = null)
    {
        var options = Options.Create(new BranchBoxCloudAgentOptions { IdentityDirectory = _directory });
        var paths = installRoot == null ? new BranchBoxPaths(options) : new BranchBoxPaths(options, installRoot);
        return new BranchBoxClock(
            timeProvider,
            Options.Create(new BranchBoxClockOptions { Enabled = enabled }),
            paths,
            NullLogger<BranchBoxClock>.Instance);
    }

    [SupportedOSPlatform("windows")]
    private static void DenyFileCreation(DirectoryInfo directory)
    {
        var security = directory.GetAccessControl();
        security.AddAccessRule(CreateFilesRule());
        directory.SetAccessControl(security);
    }

    [SupportedOSPlatform("windows")]
    private static void AllowFileCreation(DirectoryInfo directory)
    {
        if (!directory.Exists) return;
        var security = directory.GetAccessControl();
        security.RemoveAccessRule(CreateFilesRule());
        directory.SetAccessControl(security);
    }

    [SupportedOSPlatform("windows")]
    private static FileSystemAccessRule CreateFilesRule() => new(
        WindowsIdentity.GetCurrent().User!,
        FileSystemRights.CreateFiles,
        InheritanceFlags.None,
        PropagationFlags.None,
        AccessControlType.Deny);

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
