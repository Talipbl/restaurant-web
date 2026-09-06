using Restaurant.Sync.Entities;
using Restaurant.Sync.Outbox;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace Restaurant.Sync.Tests.Outbox;

public sealed class FakeSyncCommandClient : ISyncCommandClient
{
    private readonly ConcurrentQueue<SyncCommandSendResult> _results = new();
    private readonly ConcurrentQueue<long> _sentSequences = new();

    public IReadOnlyCollection<long> SentSequences => _sentSequences.ToArray();

    public void Enqueue(SyncCommandSendResult result) => _results.Enqueue(result);

    public void Reset()
    {
        while (_results.TryDequeue(out _)) { }
        while (_sentSequences.TryDequeue(out _)) { }
    }

    public Task<SyncCommandSendResult> SendAsync(
        SyncCommand command,
        CancellationToken cancellationToken = default)
    {
        _sentSequences.Enqueue(command.Seq);
        return Task.FromResult(
            _results.TryDequeue(out var result) ? result : SyncCommandSendResult.Success());
    }
}
