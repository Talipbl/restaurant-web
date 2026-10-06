using Restaurant.Sync.Dtos;
using Restaurant.Sync.Runtime;
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace Restaurant.Sync.Tests.DefinitionSync;

/// <summary>Tanım kanalı kutu tüketicisinin taşıma katmanı test ikizi.</summary>
public sealed class FakeDefinitionSyncClient : IDefinitionSyncClient
{
    private readonly Queue<DefinitionSyncBatchDto> _responses = new();

    public int FetchCount { get; private set; }
    public string? LastKnownHash { get; private set; }
    public string? LastExpectedHash { get; private set; }
    public int LastBatchIndex { get; private set; }

    public void Reset()
    {
        _responses.Clear();
        FetchCount = 0;
        LastKnownHash = null;
        LastExpectedHash = null;
        LastBatchIndex = 0;
    }

    public void Enqueue(DefinitionSyncBatchDto response) => _responses.Enqueue(response);

    public Task<DefinitionSyncBatchDto> FetchAsync(
        string? knownHash,
        string? expectedHash,
        int batchIndex,
        CancellationToken cancellationToken = default)
    {
        FetchCount++;
        LastKnownHash = knownHash;
        LastExpectedHash = expectedHash;
        LastBatchIndex = batchIndex;

        if (_responses.Count == 0)
        {
            throw new InvalidOperationException("Tanım senkronu test cevabı hazırlanmadı.");
        }

        return Task.FromResult(_responses.Dequeue());
    }
}
