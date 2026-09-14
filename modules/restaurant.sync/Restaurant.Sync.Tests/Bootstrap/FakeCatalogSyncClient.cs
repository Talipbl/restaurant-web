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

    public void Reset()
    {
        _pages.Clear();
        FetchCount = 0;
        FailNextFetch = false;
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
        CancellationToken cancellationToken = default)
    {
        FetchCount++;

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
