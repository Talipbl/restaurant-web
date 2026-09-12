using Restaurant.Sync.Dtos;
using Restaurant.Sync.Runtime;
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace Restaurant.Sync.Tests.Bootstrap;

/// <summary>
/// bkz. REST-319 Faz 6 - kimlik kanalının test ikizi.
///
/// <para>
/// Orkestratör için kritik olan tek şey <c>HasMore</c>: kimlik pakete girmediği için aktarımın
/// "tamam" sayılması snapshot'ın SONUNA gelmesine bağlı. Kuyruğa konan sayfalar sırayla dönülür;
/// kuyruk bitince snapshot tamamlanmış sayılır.
/// </para>
/// </summary>
public sealed class FakeIdentitySyncClient : IIdentitySyncClient
{
    private readonly Queue<IdentitySnapshotDto> _pages = new();

    public int FetchCount { get; private set; }

    /// <summary>Bulut erişilemez taklidi.</summary>
    public bool FailNextFetch { get; set; }

    /// <summary>Kutu tanınmadı taklidi (200 + Accepted=false).</summary>
    public bool RejectNextFetch { get; set; }

    public void Reset()
    {
        _pages.Clear();
        FetchCount = 0;
        FailNextFetch = false;
        RejectNextFetch = false;
    }

    /// <summary>Sayfa sınırına takılmış bir tur ekler; son sayfa <c>HasMore=false</c> ile gelir.</summary>
    public void EnqueuePage(bool hasMore)
    {
        _pages.Enqueue(new IdentitySnapshotDto
        {
            Accepted = true,
            HasMore = hasMore,
            Version = DateTime.UtcNow
        });
    }

    public Task<IdentitySnapshotDto> FetchAsync(DateTime? since, CancellationToken cancellationToken = default)
    {
        FetchCount++;

        if (FailNextFetch)
        {
            FailNextFetch = false;
            throw new TimeoutException("Bulut erişilemez taklidi.");
        }

        if (RejectNextFetch)
        {
            RejectNextFetch = false;

            return Task.FromResult(new IdentitySnapshotDto { Accepted = false });
        }

        var page = _pages.Count > 0
            ? _pages.Dequeue()
            : new IdentitySnapshotDto { Accepted = true, HasMore = false, Version = DateTime.UtcNow };

        return Task.FromResult(page);
    }
}
