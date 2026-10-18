using Microsoft.Extensions.Logging;
using System.Globalization;

namespace Restaurant.Sync.Bootstrap;

/// <summary>
/// Başlangıç aktarımının parti boyutunu kutunun yerel ayarından çözer.
///
/// <para>
/// Geçersiz değer aktarımı durdurmaz: bir yapılandırma hatası şubenin geçişini kilitlememeli. Kutu
/// varsayılanı kullanır ve günlüğe uyarı yazar. Ayarın hiç tanımlı olmaması normal kurulumdur, uyarı
/// yazılmaz.
/// </para>
/// </summary>
public static class BootstrapPartitionSize
{
    public const int DefaultValue = 2000;

    public static int Resolve(string? configured, ILogger logger)
    {
        if (configured == null)
        {
            return DefaultValue;
        }

        if (int.TryParse(configured.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var value)
            && value > 0)
        {
            return value;
        }

        logger.LogWarning(
            "BranchBox:Bootstrap:PartitionSize değeri geçersiz ({Configured}); varsayılan parti boyutu {Default} kullanılıyor.",
            configured,
            DefaultValue);

        return DefaultValue;
    }
}
