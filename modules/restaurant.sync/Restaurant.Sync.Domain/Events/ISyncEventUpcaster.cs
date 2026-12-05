using Restaurant.Sync.Bootstrap;

namespace Restaurant.Sync.Events;

/// <summary>
/// Bir olay tipinin <see cref="FromVersion"/> şema sürümündeki gövdesini bir üst sürüme çevirir.
/// Yalnız alanın adı, tipi ya da anlamı değiştiğinde yazılır; yeni alan için yazılmaz, onu okuma
/// kararı varsayılan ya da <c>null</c> ile doldurur.
/// </summary>
public interface ISyncEventUpcaster
{
    string EventType { get; }

    int FromVersion { get; }

    /// <summary>Verilen gövdeyi değiştirebilir; çağıran gövdenin kopyasını verir.</summary>
    BootstrapRow Upcast(BootstrapRow body);
}
