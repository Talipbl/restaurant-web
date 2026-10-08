using Restaurant.Sync.Dtos;
using Restaurant.Sync.Runtime;
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace Restaurant.Sync.Tests.Bootstrap;

/// <summary>Başlangıç orkestratörünün katalog kanalını sayfa sonuna kadar koştuğunu sınayan ikiz.</summary>
public sealed class FakeCatalogSyncClient : ICatalogSyncClient
{
    private readonly Queue<CatalogSnapshotDto> _pages = new();

    public int FetchCount { get; private set; }

    public bool FailNextFetch { get; set; }

    /// <summary>Servisin son istekte gönderdiği imleç; "bilinen imleç yok" davranışını sınamak için.</summary>
    public DateTime? LastSince { get; private set; }

    public Guid? LastFeedGeneration { get; private set; }

    public long? LastAfterSequence { get; private set; }

    public void Reset()
    {
        _pages.Clear();
        FetchCount = 0;
        FailNextFetch = false;
        LastSince = null;
        LastFeedGeneration = null;
        LastAfterSequence = null;
    }

    public void EnqueuePage(bool hasMore)
    {
        _pages.Enqueue(Page(hasMore));
    }

    public void EnqueuePage(CatalogSnapshotDto page)
    {
        _pages.Enqueue(page);
    }

    public Task<CatalogSnapshotDto> FetchAsync(
        DateTime? since,
        Guid? feedGeneration,
        long? afterSequence,
        CancellationToken cancellationToken = default)
    {
        LastFeedGeneration = feedGeneration;
        LastAfterSequence = afterSequence;

        return FetchAsync(since, cancellationToken);
    }

    public Task<CatalogSnapshotDto> FetchAsync(
        DateTime? since,
        CancellationToken cancellationToken = default)
    {
        FetchCount++;
        LastSince = since;

        if (FailNextFetch)
        {
            FailNextFetch = false;
            throw new TimeoutException("Bulut erişilemez taklidi.");
        }

        return Task.FromResult(_pages.Count > 0 ? _pages.Dequeue() : Page(hasMore: false));
    }

    private static CatalogSnapshotDto Page(bool hasMore) => new()
    {
        Accepted = true,
        IsFullSnapshot = true,
        HasMore = hasMore,
        ServerTime = DateTime.UtcNow,
        Version = DateTime.UtcNow
    };
}
