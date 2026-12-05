using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Restaurant.Sync.Entities;
using Restaurant.Sync.Events;

namespace Restaurant.Sync.Tests.Events.Dispatch;

/// <summary>
/// Gönderilen olayları sırasıyla kaydeder. Akış başına bir yanıt kuralı verilebilir; kural yoksa
/// olay kabul edilir. Gönderimi gerçek alım servisine yönlendirmek için <see cref="Forward"/> kullanılır.
/// </summary>
public sealed class FakeSyncEventClient : ISyncEventClient
{
    private readonly ConcurrentQueue<(string StreamId, long StreamSeq)> _sent = new();
    private readonly ConcurrentDictionary<string, Func<SyncEventOutbox, SyncEventSendResult>> _rules = new(StringComparer.Ordinal);

    public IReadOnlyCollection<(string StreamId, long StreamSeq)> Sent => _sent.ToArray();

    public Func<SyncEventOutbox, CancellationToken, Task<SyncEventSendResult>>? Forward { get; set; }

    public void Respond(string streamId, Func<SyncEventOutbox, SyncEventSendResult> rule) => _rules[streamId] = rule;

    public void Reset()
    {
        while (_sent.TryDequeue(out _)) { }
        _rules.Clear();
        Forward = null;
    }

    public Task<SyncEventSendResult> SendAsync(SyncEventOutbox @event, CancellationToken cancellationToken = default)
    {
        _sent.Enqueue((@event.StreamId, @event.StreamSeq));

        if (_rules.TryGetValue(@event.StreamId, out var rule))
        {
            return Task.FromResult(rule(@event));
        }

        return Forward != null ? Forward(@event, cancellationToken) : Task.FromResult(SyncEventSendResult.Success());
    }
}
