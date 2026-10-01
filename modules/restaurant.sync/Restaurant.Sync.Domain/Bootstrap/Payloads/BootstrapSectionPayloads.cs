using System;
using System.Collections.Generic;

namespace Restaurant.Sync.Bootstrap.Payloads;

/// <summary>
/// bkz. REST-319 - bir bölümün tel üzerindeki içeriği: entity tipi → satırlar.
///
/// <para>
/// Önceki tasarım bölüm başına tipli bir payload sınıfı tanımlıyor ve entity'leri CLR property
/// üzerinden serileştiriyordu. Bu, <c>private set</c> alanları sessizce düşürüyordu
/// (<c>OrderSequence.LastNumber</c> 3 → 0). Satırlar artık <see cref="BootstrapRow"/> olarak,
/// EF metadata'sı üzerinden taşınıyor; bölüm başına ayrı bir payload sınıfına da gerek kalmadı.
/// </para>
///
/// <para>
/// Anahtar entity'nin <c>Type.FullName</c>'idir. Kutu bu adı kendi EF modelinde arar; bulamazsa
/// bölümü uygulamaz — iki tarafın modeli ayrışmışsa bu, şema sürümü kontrolünün kaçırdığı bir
/// uyumsuzluğu yakalamanın son yoludur.
/// </para>
/// </summary>
public class BootstrapSectionContent
{
    public Dictionary<string, List<BootstrapRow>> Entities { get; set; } = new(StringComparer.Ordinal);

    /// <summary>Bölümdeki kök satır sayısı; owned çocuklar sayılmaz (kökle birlikte gelirler).</summary>
    public long CountRootRows()
    {
        var total = 0L;

        foreach (var rows in Entities.Values)
        {
            total += rows.Count;
        }

        return total;
    }
}
