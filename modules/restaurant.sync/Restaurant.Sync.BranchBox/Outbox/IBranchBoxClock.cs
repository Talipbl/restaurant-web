using System;
using Restaurant.Devices.Enums;

namespace Restaurant.Sync.Outbox;

public sealed record BranchBoxClockSnapshot(
    BranchBoxClockStatus Status,
    DateTime BoxTime,
    DateTime? LastSynchronizedAt,
    long? DriftMilliseconds,
    long? RoundTripMilliseconds,
    int BackwardJumpCount,
    DateTime? LastBackwardJumpAt);

/// <summary>
/// BranchBox satış operasyonlarının tek zaman kaynağı. Bulut host'u bu sözleşmeyi kullanmaz.
/// </summary>
public interface IBranchBoxClock
{
    DateTime Now { get; }

    BranchBoxClockSnapshot GetSnapshot();

    void Synchronize(DateTime serverTime, TimeSpan roundTrip);
}
