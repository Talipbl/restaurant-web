using System.Text.Json;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Restaurant.BranchBox.Cloud;
using Restaurant.Devices.Enums;
using Restaurant.Sync.Outbox;

namespace Restaurant.BranchBox.Clock;

/// <summary>
/// Bulut saatini monoton sayaçla ilerletir. Sistem saati geri alınsa bile satış zamanı geri gitmez.
/// </summary>
public sealed class BranchBoxClock : IBranchBoxClock
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web) { WriteIndented = true };
    private readonly object _gate = new();
    private readonly TimeProvider _timeProvider;
    private readonly BranchBoxClockOptions _options;
    private readonly BranchBoxPaths _paths;
    private readonly ILogger<BranchBoxClock> _logger;
    private DateTime _anchorUtc;
    private long _anchorTimestamp;
    private DateTime _lastIssuedUtc;
    private DateTime _lastRawUtc;
    private long _lastRawTimestamp;
    private DateTime? _lastSynchronizedAt;
    private long? _driftMilliseconds;
    private long? _roundTripMilliseconds;
    private int _backwardJumpCount;
    private DateTime? _lastBackwardJumpAt;

    public BranchBoxClock(TimeProvider timeProvider, IOptions<BranchBoxClockOptions> options,
        BranchBoxPaths paths, ILogger<BranchBoxClock> logger)
    {
        _timeProvider = timeProvider;
        _options = options.Value;
        _paths = paths;
        _logger = logger;
        var raw = RawUtcNow();
        var stamp = _timeProvider.GetTimestamp();
        _anchorUtc = _lastIssuedUtc = _lastRawUtc = raw;
        _anchorTimestamp = _lastRawTimestamp = stamp;
        LoadState(raw);
    }

    public DateTime Now
    {
        get
        {
            lock (_gate)
            {
                var stamp = _timeProvider.GetTimestamp();
                var raw = RawUtcNow();
                DetectBackwardJump(raw, stamp);
                var candidate = _options.Enabled && _lastSynchronizedAt.HasValue
                    ? _anchorUtc + _timeProvider.GetElapsedTime(_anchorTimestamp, stamp)
                    : raw;
                if (_options.Enabled && _lastSynchronizedAt.HasValue)
                {
                    _driftMilliseconds = (long)Math.Round((raw - candidate).TotalMilliseconds);
                }
                if (candidate < _lastIssuedUtc)
                {
                    RecordBackwardJump(raw, _lastIssuedUtc - candidate);
                    candidate = _lastIssuedUtc;
                }

                _lastIssuedUtc = candidate;
                _lastRawUtc = raw;
                _lastRawTimestamp = stamp;
                return candidate;
            }
        }
    }

    public void Synchronize(DateTime serverTime, TimeSpan roundTrip)
    {
        lock (_gate)
        {
            var stamp = _timeProvider.GetTimestamp();
            var raw = RawUtcNow();
            var normalized = serverTime.Kind == DateTimeKind.Utc ? serverTime : serverTime.ToUniversalTime();
            var estimatedServerNow = normalized + TimeSpan.FromTicks(Math.Max(0, roundTrip.Ticks) / 2);
            if (estimatedServerNow < _lastIssuedUtc)
            {
                RecordBackwardJump(raw, _lastIssuedUtc - estimatedServerNow);
                estimatedServerNow = _lastIssuedUtc;
            }

            _anchorUtc = estimatedServerNow;
            _anchorTimestamp = stamp;
            _lastIssuedUtc = estimatedServerNow;
            _lastSynchronizedAt = estimatedServerNow;
            _driftMilliseconds = (long)Math.Round((raw - estimatedServerNow).TotalMilliseconds);
            _roundTripMilliseconds = (long)Math.Round(Math.Max(0, roundTrip.TotalMilliseconds));
            _lastRawUtc = raw;
            _lastRawTimestamp = stamp;
            PersistState();
        }
    }

    public BranchBoxClockSnapshot GetSnapshot()
    {
        lock (_gate)
        {
            var now = Now;
            var status = !_options.Enabled || !_lastSynchronizedAt.HasValue
                ? BranchBoxClockStatus.Unsynchronized
                : now - _lastSynchronizedAt.Value > _options.SynchronizationStaleThreshold ||
                  Math.Abs(_driftMilliseconds ?? 0) > _options.DriftWarningThreshold.TotalMilliseconds ||
                  (_lastBackwardJumpAt.HasValue && _lastBackwardJumpAt.Value > _lastSynchronizedAt.Value)
                    ? BranchBoxClockStatus.Warning
                    : BranchBoxClockStatus.Healthy;
            return new(status, now, _lastSynchronizedAt, _driftMilliseconds, _roundTripMilliseconds,
                _backwardJumpCount, _lastBackwardJumpAt);
        }
    }

    private void DetectBackwardJump(DateTime raw, long stamp)
    {
        var expected = _lastRawUtc + _timeProvider.GetElapsedTime(_lastRawTimestamp, stamp);
        if (raw < expected - _options.BackwardJumpTolerance)
        {
            RecordBackwardJump(raw, expected - raw);
        }
    }

    private void RecordBackwardJump(DateTime raw, TimeSpan difference)
    {
        _backwardJumpCount++;
        _lastBackwardJumpAt = _lastIssuedUtc;
        _logger.LogWarning(
            "BranchBox saati geriye gitti. RawUtc={RawUtc}, LastIssuedUtc={LastIssuedUtc}, DifferenceMs={DifferenceMs}",
            raw, _lastIssuedUtc, (long)difference.TotalMilliseconds);
        PersistState();
    }

    private void LoadState(DateTime raw)
    {
        try
        {
            // Eski konum (updater'ın state/ dizini) yalnız yeni konumda dosya yokken okunur; ardından
            // durum yeni konuma yazılır, böylece taşıma bir kez olur.
            var migrateFromLegacy = !File.Exists(_paths.ClockStatePath) &&
                                    _paths.LegacyClockStatePath != null && File.Exists(_paths.LegacyClockStatePath);
            var sourcePath = migrateFromLegacy ? _paths.LegacyClockStatePath! : _paths.ClockStatePath;
            if (!File.Exists(sourcePath)) return;
            var state = JsonSerializer.Deserialize<PersistedClockState>(File.ReadAllText(sourcePath), JsonOptions);
            if (state == null) return;
            _lastIssuedUtc = state.LastIssuedUtc > raw ? state.LastIssuedUtc : raw;
            _lastSynchronizedAt = state.LastSynchronizedAt;
            _driftMilliseconds = state.DriftMilliseconds;
            _roundTripMilliseconds = state.RoundTripMilliseconds;
            _backwardJumpCount = state.BackwardJumpCount;
            _lastBackwardJumpAt = state.LastBackwardJumpAt;
            if (state.LastIssuedUtc > raw + _options.BackwardJumpTolerance)
            {
                RecordBackwardJump(raw, state.LastIssuedUtc - raw);
            }
            _anchorUtc = _lastIssuedUtc;
            _anchorTimestamp = _timeProvider.GetTimestamp();
            if (migrateFromLegacy) PersistState();
        }
        catch (Exception exception) when (exception is IOException or JsonException or UnauthorizedAccessException)
        {
            _logger.LogWarning("BranchBox saat durumu okunamadı: {ExceptionType}", exception.GetType().Name);
        }
    }

    private void PersistState()
    {
        try
        {
            Directory.CreateDirectory(_paths.StateDirectory);
            var temporary = _paths.ClockStatePath + ".tmp";
            var state = new PersistedClockState(_lastIssuedUtc, _lastSynchronizedAt, _driftMilliseconds,
                _roundTripMilliseconds, _backwardJumpCount, _lastBackwardJumpAt);
            File.WriteAllText(temporary, JsonSerializer.Serialize(state, JsonOptions));
            File.Move(temporary, _paths.ClockStatePath, overwrite: true);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            _logger.LogWarning("BranchBox saat durumu yazılamadı: {ExceptionType}", exception.GetType().Name);
        }
    }

    private DateTime RawUtcNow() => _timeProvider.GetUtcNow().UtcDateTime;

    private sealed record PersistedClockState(DateTime LastIssuedUtc, DateTime? LastSynchronizedAt,
        long? DriftMilliseconds, long? RoundTripMilliseconds, int BackwardJumpCount,
        DateTime? LastBackwardJumpAt);
}
