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

    /// <summary>Servisin son istekte gönderdiği imleç; "bilinen imleç yok" davranışını sınamak için.</summary>
    public DateTime? LastSince { get; private set; }

    public Guid? LastFeedGeneration { get; private set; }

    public long? LastAfterSequence { get; private set; }

    /// <summary>Bulut erişilemez taklidi.</summary>
    public bool FailNextFetch { get; set; }

    /// <summary>Kutu tanınmadı taklidi (200 + Accepted=false).</summary>
    public bool RejectNextFetch { get; set; }

    /// <summary>Doluysa istekler kuyruk yerine bu istemciye (ör. gerçek bulut servisine) yönlenir.</summary>
    public IIdentitySyncClient? Delegate { get; private set; }

    /// <summary>Yöntem olarak yazıldı: genel setter'lı özelliği konteyner enjekte eder ve kayıtlı ikiz kendi kendine bağlanıp taşar.</summary>
    public void ForwardTo(IIdentitySyncClient? client) => Delegate = client;

    public void Reset()
    {
        _pages.Clear();
        Delegate = null;
        FetchCount = 0;
        LastSince = null;
        LastFeedGeneration = null;
        LastAfterSequence = null;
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

    public Task<IdentitySnapshotDto> FetchAsync(DateTime? since, Guid? feedGeneration,
        long? afterSequence, CancellationToken cancellationToken = default)
    {
        LastFeedGeneration = feedGeneration;
        LastAfterSequence = afterSequence;

        if (Delegate != null)
        {
            FetchCount++;
            LastSince = since;
            return Delegate.FetchAsync(since, feedGeneration, afterSequence, cancellationToken);
        }

        return FetchAsync(since, cancellationToken);
    }

    public async Task<IdentitySnapshotDto> FetchAsync(DateTime? since, CancellationToken cancellationToken = default)
    {
        LastSince = since;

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
