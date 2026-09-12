using System;
using System.Threading;

namespace Restaurant.Shared.Sync;

/// <summary>
/// bkz. REST-319 - kutunun başlangıç paketini uyguladığı bağlam.
///
/// <para>
/// Import, normal bir kullanıcı komutu gibi <b>fiziksel yan etki üretmemelidir</b>: geçmiş bir
/// siparişi yazmak mutfağa fiş bastırmamalı, çekmece açmamalı, stok tüketmemeli veya buluta
/// komut göndermemelidir. Bunlar zaten geçmişte olmuş şeylerdir.
/// </para>
///
/// <para>
/// Bunun için <b>ayrı bir sınıflandırma kurulmadı</b>: <see cref="ReplayBehaviorAttribute"/>
/// aynı soruyu zaten cevaplıyor ("bu tüketici gecikmeli/yeniden kurulan bir yazımda çalışmalı
/// mı") ve her event tüketicisi onunla sınıflandırılmadan host açılmıyor. İkinci bir
/// sınıflandırma, aynı handler için iki farklı cevabın zamanla ayrışması demek olurdu.
/// <see cref="ReplayEventInterceptor"/> bu iki bağlamı birlikte sorar.
/// </para>
///
/// <para>
/// <see cref="ReplayContext"/>'ten ayrı durmasının sebebi ise semantik: replay bir KOMUTU
/// yeniden yürütür ve komut kimliği/zamanı taşır; bootstrap import ise komut değil, hazır
/// satırların yazımıdır — taşıyacak bir komut kimliği yoktur.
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
