using System;
using System.Collections.Generic;
using System.Threading;

namespace Restaurant.Shared.Sync;

/// <summary>
/// Bulutun, kutudan gelen bir aggregate durumunu kendi tablolarına yazdığı bağlam.
///
/// <para>
/// Projeksiyon hazır bir durumu kopyalar: yansıtılan aggregate'in oluşturma ve değiştirme bilgileri
/// (kim, ne zaman) kutudaki değerdir, bulut bunları kendi saatiyle ve kullanıcısıyla ezmez. Kural
/// yalnız bağlama eklenen nesneye uygulanır; aynı kayıtta bulutun kendi yazdığı kayıtlar (ör.
/// sahiplik devri) normal denetim alanlarını alır. Nesne, değerleri yazılmadan önce eklenmelidir:
/// owned çocuk değişince ABP ana kaydın değiştirme alanlarını değişiklik algılaması sırasında basar.
/// </para>
///
/// <para>
/// Projeksiyon fiziksel yan etki üretmez; <see cref="ReplayEventInterceptor"/> bu bağlamı replay ve
/// başlangıç paketiyle birlikte sorar.
/// </para>
/// </summary>
public static class SyncProjectionScope
{
    private static readonly AsyncLocal<HashSet<object>?> Slot = new();

    public static bool IsProjecting => Slot.Value != null;

    /// <summary>Nesne şu anki projeksiyonda kutudan gelen durumu taşıyor mu.</summary>
    public static bool IsProjected(object target) => Slot.Value?.Contains(target) == true;

    public static IDisposable Begin()
    {
        var previous = Slot.Value;
        Slot.Value = new HashSet<object>(ReferenceEqualityComparer.Instance);
        return new Restore(previous);
    }

    /// <summary>Nesneyi açık projeksiyona ekler; projeksiyon yoksa hiçbir şey yapmaz.</summary>
    public static void Include(object projected) => Slot.Value?.Add(projected);

    private sealed class Restore(HashSet<object>? previous) : IDisposable
    {
        public void Dispose() => Slot.Value = previous;
    }
}
