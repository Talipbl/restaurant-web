using Restaurant.Sync.Dtos;
using Restaurant.Sync.Runtime;
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace Restaurant.Sync.Tests.Bootstrap;

/// <summary>
/// Kimlik kanalının test ikizi.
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
        FetchGate = null;
        _inFlight = 0;
        _waitingAtGate = 0;
        _maxConcurrentFetches = 0;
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

    /// <summary>Hazır bir sayfa ekler (ör. değişiklik akışı zarfları taşıyan).</summary>
    public void EnqueuePage(IdentitySnapshotDto page) => _pages.Enqueue(page);

    /// <summary>
    /// Doluysa her istek bu kapı açılana kadar bekler; eşzamanlı turların aynı anda buluta
    /// çıkıp çıkmadığını ölçmek için (bkz. <see cref="MaxConcurrentFetches"/>).
    /// </summary>
    public TaskCompletionSource? FetchGate { get; set; }

    /// <summary>Kapıda bekleyen istek sayısı; test kapıyı açmadan önce buna bakar.</summary>
    public int WaitingAtGate => Volatile.Read(ref _waitingAtGate);

    public int MaxConcurrentFetches => Volatile.Read(ref _maxConcurrentFetches);

    private int _inFlight;
    private int _waitingAtGate;
    private int _maxConcurrentFetches;

    public async Task<IdentitySnapshotDto> FetchAsync(DateTime? since, CancellationToken cancellationToken = default)
    {
        var inFlight = Interlocked.Increment(ref _inFlight);
        InterlockedMax(ref _maxConcurrentFetches, inFlight);

        try
        {
            if (FetchGate != null)
            {
                Interlocked.Increment(ref _waitingAtGate);
                await FetchGate.Task.WaitAsync(cancellationToken);
                Interlocked.Decrement(ref _waitingAtGate);
            }

            lock (_pages)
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

                    return new IdentitySnapshotDto { Accepted = false };
                }

                return _pages.Count > 0
                    ? _pages.Dequeue()
                    : new IdentitySnapshotDto { Accepted = true, HasMore = false, Version = DateTime.UtcNow };
            }
        }
        finally
        {
            Interlocked.Decrement(ref _inFlight);
        }
    }

    private static void InterlockedMax(ref int target, int value)
    {
        int current;
        while (value > (current = Volatile.Read(ref target)) &&
               Interlocked.CompareExchange(ref target, value, current) != current)
        {
        }
    }
}
