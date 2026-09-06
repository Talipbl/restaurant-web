using Restaurant.Sync.Entities;
using System.Threading;
using System.Threading.Tasks;

namespace Restaurant.Sync.Outbox;

public interface ISyncCommandClient
{
    Task<SyncCommandSendResult> SendAsync(
        SyncCommand command,
        CancellationToken cancellationToken = default);
}

public sealed record SyncCommandSendResult(bool IsSuccess, bool IsPermanentFailure, string? Error)
{
    public static SyncCommandSendResult Success() => new(true, false, null);

    public static SyncCommandSendResult TransientFailure(string? error) => new(false, false, error);

    public static SyncCommandSendResult PermanentFailure(string? error) => new(false, true, error);
}
