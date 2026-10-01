using System;
using System.Text.Json;
using System.Threading;
using Volo.Abp.DependencyInjection;

namespace Restaurant.Shared.Sync;

public sealed record ReplayOperation(Guid CommandId, Guid AggregateId, DateTime OccurredAt, JsonElement SourceResult);

public interface IReplayContext
{
    ReplayOperation? Current { get; }
    IDisposable Change(ReplayOperation operation);
}

/// <summary>Yalnız doğrulanmış bulut replay yürütücüsü açar; iç içe çağrılarda bağlam geri yüklenir.</summary>
public sealed class ReplayContext : IReplayContext, ISingletonDependency
{
    private static readonly AsyncLocal<ReplayOperation?> Slot = new();
    private static readonly AsyncLocal<DateTime?> CapturedTime = new();
    public static ReplayOperation? Operation => Slot.Value;
    public static DateTime GetOperationTime(Volo.Abp.Timing.IClock clock)
        => CurrentOperationTime ?? clock.Now;

    /// <summary>Senkron komutu (kutuda yakalama, bulutta replay) kapsamındaysa operasyon zamanı; değilse null.</summary>
    public static DateTime? CurrentOperationTime => Slot.Value?.OccurredAt ?? CapturedTime.Value;

    public static IDisposable CaptureTime(DateTime time)
    {
        var previous = CapturedTime.Value;
        CapturedTime.Value = time;
        return new Restore(() => CapturedTime.Value = previous);
    }
    public ReplayOperation? Current => Slot.Value;

    public IDisposable Change(ReplayOperation operation)
    {
        var previous = Slot.Value;
        Slot.Value = operation;
        return new Restore(() => Slot.Value = previous);
    }

    private sealed class Restore(Action restore) : IDisposable
    {
        private Action? _restore = restore;
        public void Dispose() => Interlocked.Exchange(ref _restore, null)?.Invoke();
    }
}
