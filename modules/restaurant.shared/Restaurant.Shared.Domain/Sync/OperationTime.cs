using System;
using System.Threading;
using Volo.Abp.Timing;

namespace Restaurant.Shared.Sync;

/// <summary>
/// Bir şube işleminin iş zamanı. Kutuda işlem kutunun bulutla hizalı saatinden, bulut replay'inde
/// komutun gerçekleştiği andan zaman alır; ikisi de yoksa ABP saati kullanılır.
/// <para>
/// Kutu saati ABP saatinden ayrılabilir. İşlem zamanı ABP saatinden alınırsa iş günü tarihi ve
/// buluta giden zamanlar kutunun gerçek saatinden kayar.
/// </para>
/// </summary>
public static class OperationTime
{
    private static readonly AsyncLocal<DateTime?> Captured = new();

    /// <summary>İşlem bir şube işlemi ya da replay kapsamındaysa zamanı; değilse <c>null</c>.</summary>
    public static DateTime? Current => ReplayContext.Operation?.OccurredAt ?? Captured.Value;

    public static DateTime Get(IClock clock) => Current ?? clock.Now;

    /// <summary>Kutuda işlem süresince zamanı kurar; iç içe çağrılarda önceki değer geri yüklenir.</summary>
    public static IDisposable Capture(DateTime time)
    {
        var previous = Captured.Value;
        Captured.Value = time;
        return new Restore(previous);
    }

    private sealed class Restore(DateTime? previous) : IDisposable
    {
        private int _disposed;

        public void Dispose()
        {
            if (Interlocked.Exchange(ref _disposed, 1) == 0)
            {
                Captured.Value = previous;
            }
        }
    }
}
