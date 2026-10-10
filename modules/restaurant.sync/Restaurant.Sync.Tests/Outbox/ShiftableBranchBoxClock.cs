using System;
using Restaurant.Devices.Enums;
using Restaurant.Sync.Outbox;
using Volo.Abp.Timing;

namespace Restaurant.Sync.Tests.Outbox;

/// <summary>
/// Kutu saati: varsayılan olarak ABP saatiyle aynıdır. Test, kutu saatinin ABP saatinden ayrıldığı
/// durumu kurmak için saati kaydırır ve iş bitince sıfırlar.
/// </summary>
public sealed class ShiftableBranchBoxClock(IClock clock) : IBranchBoxClock
{
    public TimeSpan Offset { get; private set; }

    public DateTime Now => clock.Now + Offset;

    public void Shift(TimeSpan offset) => Offset = offset;

    public BranchBoxClockSnapshot GetSnapshot() => new(
        BranchBoxClockStatus.Unsynchronized, Now, null, null, null, 0, null);

    public void Synchronize(DateTime serverTime, TimeSpan roundTrip)
    {
    }
}
