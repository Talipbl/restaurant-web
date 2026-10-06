using System;
using System.Threading;

namespace Restaurant.Shared.Sync;

/// <summary>
/// Kutunun başlangıç paketini uyguladığı bağlam.
///
/// <para>
/// Import <b>fiziksel yan etki üretmez</b>: geçmiş siparişi yazmak fiş bastırmaz, çekmece açmaz,
/// stok tüketmez ve buluta komut göndermez.
/// </para>
///
/// <para>
/// <b>Ayrı sınıflandırma yoktur:</b> <see cref="ReplayBehaviorAttribute"/> aynı soruyu cevaplar ve
/// <see cref="ReplayEventInterceptor"/> iki bağlamı birlikte sorar; ikinci sınıflandırma aynı handler
/// için iki cevabı zamanla ayrıştırırdı.
/// </para>
///
/// <para>
/// <see cref="ReplayContext"/>'ten ayrıdır, çünkü replay komut kimliği ve zamanı taşıyan bir KOMUTU
/// yeniden yürütür; import ise hazır satırların yazımıdır.
/// </para>
/// </summary>
public static class BootstrapImportScope
{
    private static readonly AsyncLocal<bool> Slot = new();

    /// <summary>Şu anki akış bir başlangıç paketi uyguluyor mu.</summary>
    public static bool IsImporting => Slot.Value;

    /// <summary>
    /// Import bağlamını açar. İç içe çağrılarda ve paralel akışlarda önceki değer geri yüklenir
    /// (<see cref="ReplayContext"/> ile aynı desen).
    /// </summary>
    public static IDisposable Begin()
    {
        var previous = Slot.Value;
        Slot.Value = true;

        return new Restore(() => Slot.Value = previous);
    }

    private sealed class Restore(Action restore) : IDisposable
    {
        private Action? _restore = restore;

        public void Dispose() => Interlocked.Exchange(ref _restore, null)?.Invoke();
    }
}
