using System.Text.Json;
using System.Text.Json.Serialization;

namespace Restaurant.Sync.Bootstrap;

/// <summary>
/// bkz. REST-319 - bölüm içeriklerinin serileştirme ayarları.
///
/// <para>
/// Ayarlar <b>deterministik</b> olmak zorunda: aynı veri her üretimde aynı byte'ları vermeli ki
/// yeniden istenen chunk'ın SHA-256 özeti tutsun. Bu yüzden girinti yok ve alan sırası tipin
/// bildirim sırasıyla sabit.
/// </para>
/// </summary>
public static class BootstrapJson
{
    public static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = false,

        // Null alanlar yazılır: kutu tarafındaki uygulayıcı "alan yok" ile "alan null" arasında
        // ayrım yapmak zorunda kalmasın - ikisi farklı anlamlara gelirse sessiz veri kaybı olur.
        DefaultIgnoreCondition = JsonIgnoreCondition.Never,

        // Referans döngüleri (ör. owned koleksiyonların kökü) serileştirmeyi kilitlemesin.
        ReferenceHandler = ReferenceHandler.IgnoreCycles
    };
}
