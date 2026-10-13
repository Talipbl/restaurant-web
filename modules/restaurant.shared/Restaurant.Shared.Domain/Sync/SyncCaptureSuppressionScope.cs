using System;
using System.Threading;

namespace Restaurant.Shared.Sync;

/// <summary>
/// Kutuda aşağı kanalın buluttan gelen veriyi yazdığı bağlam: bu yazımlar buluta olay olarak geri
/// gönderilmez. Yukarı akan bir tipi yazan aşağı kanal (tanım kanalının satınalma siparişi) olmadan
/// kutunun kendi işlemi gibi yansıtılırdı.
///
/// <para>
/// <see cref="BootstrapImportScope"/>'tan ayrıdır: o kapsam yerel olay işleyicilerini ve şube işletim
/// durumunu da etkiler; bu kapsam yalnız olay yakalamayı kapatır.
/// </para>
/// </summary>
public static class SyncCaptureSuppressionScope
{
    private static readonly AsyncLocal<bool> Slot = new();

    /// <summary>Şu anki akışta olay yakalama kapalı mı.</summary>
    public static bool IsSuppressed => Slot.Value;

    /// <summary>Kapsamı açar; iç içe çağrılarda ve paralel akışlarda önceki değer geri yüklenir.</summary>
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
