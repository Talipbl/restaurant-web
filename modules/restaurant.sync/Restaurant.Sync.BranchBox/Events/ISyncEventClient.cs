using System.Threading;
using System.Threading.Tasks;
using Restaurant.Sync.Entities;

namespace Restaurant.Sync.Events;

public interface ISyncEventClient
{
    Task<SyncEventSendResult> SendAsync(SyncEventOutbox @event, CancellationToken cancellationToken = default);
}

public sealed record SyncEventSendResult(bool IsSuccess, bool IsPermanentFailure, string? Error)
{
    public static SyncEventSendResult Success() => new(true, false, null);

    public static SyncEventSendResult TransientFailure(string? error) => new(false, false, error);

    public static SyncEventSendResult PermanentFailure(string? error) => new(false, true, error);
}
