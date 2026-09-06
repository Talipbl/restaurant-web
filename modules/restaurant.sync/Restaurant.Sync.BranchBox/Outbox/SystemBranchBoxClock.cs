using Volo.Abp.DependencyInjection;
using System;
using Restaurant.Devices.Enums;
using Volo.Abp.Timing;

namespace Restaurant.Sync.Outbox;

/// <summary>Saf modül/test host'ları için yan etkisiz varsayılan; gerçek kutu host'u bunu değiştirir.</summary>
public sealed class SystemBranchBoxClock(IClock clock) : IBranchBoxClock, ITransientDependency
{
    public DateTime Now => clock.Now;

    public BranchBoxClockSnapshot GetSnapshot() => new(
        BranchBoxClockStatus.Unsynchronized, clock.Now, null, null, null, 0, null);

    public void Synchronize(DateTime serverTime, TimeSpan roundTrip)
    {
    }
}
