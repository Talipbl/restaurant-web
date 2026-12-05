using System.Collections.Generic;

namespace Restaurant.Sync.Bootstrap.Payloads;

/// <summary>
/// Başlangıç paketindeki bir bölümün akış birimi: bir kök kayıt ve ona bağlı bütün kayıtlar.
///
/// <para>
/// Kutu partiyi bu birimlerden keser; bir kök ile bağlı kayıtları hiçbir zaman iki partiye bölünmez.
/// Siparişte kök siparişin kendisidir (owned satırları ve seçili modifiyeleriyle), bağlı kümeler
/// ödemeler ve sahiplik geçmişidir. Bağsız tipler bağlı kümesi boş kök olarak akışa girer.
/// </para>
/// </summary>
public class BootstrapRootGroup
{
    /// <summary>Kök entity'nin <c>Type.FullName</c>'i.</summary>
    public string Type { get; set; } = string.Empty;

    public BootstrapRow Row { get; set; } = new();

    public List<BootstrapAttachedRows> Attached { get; set; } = new();

    /// <summary>
    /// Grubun kayıt sayısı: kök + bağlı satırlar. Owned çocuklar sayılmaz, kökle birlikte gelirler
    /// (bölümün manifestteki sayısıyla aynı sayım).
    /// </summary>
    public long CountRecords()
    {
        var total = 1L;

        foreach (var attached in Attached)
        {
            total += attached.Rows.Count;
        }

        return total;
    }
}

/// <summary>Bir köke bağlı, aynı tipten satırlar.</summary>
public class BootstrapAttachedRows
{
    /// <summary>Bağlı entity'nin <c>Type.FullName</c>'i.</summary>
    public string Type { get; set; } = string.Empty;

    /// <summary>Satırı köke bağlayan alanın EF adı (ör. <c>OrderId</c>); değeri kökün anahtarıdır.</summary>
    public string LinkProperty { get; set; } = string.Empty;

    public List<BootstrapRow> Rows { get; set; } = new();
}
