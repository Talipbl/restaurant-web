using Microsoft.Extensions.Diagnostics.HealthChecks;
using Restaurant.Devices.Enums;
using Restaurant.Sync.Outbox;

namespace Restaurant.BranchBox.Clock;

public sealed class BranchBoxClockHealthCheck(IBranchBoxClock clock) : IHealthCheck
{
    public Task<HealthCheckResult> CheckHealthAsync(
        HealthCheckContext context,
        CancellationToken cancellationToken = default)
    {
        var snapshot = clock.GetSnapshot();
        var data = new Dictionary<string, object>
        {
            ["status"] = snapshot.Status.ToString(),
            ["boxTime"] = snapshot.BoxTime,
            ["backwardJumpCount"] = snapshot.BackwardJumpCount
        };
        if (snapshot.LastSynchronizedAt.HasValue) data["lastSynchronizedAt"] = snapshot.LastSynchronizedAt.Value;
        if (snapshot.DriftMilliseconds.HasValue) data["driftMilliseconds"] = snapshot.DriftMilliseconds.Value;

        return Task.FromResult(snapshot.Status == BranchBoxClockStatus.Healthy
            ? HealthCheckResult.Healthy("Kutu saati bulutla senkron.", data)
            : HealthCheckResult.Degraded("Kutu saati senkron değil veya kabul edilen sapma aşıldı.", data: data));
    }
}
