using System.Threading.Tasks;

namespace Restaurant.Sync.Bootstrap;

/// <summary>
/// bkz. REST-319 - paketi üreten bulutun veritabanı şema sürümü.
///
/// <para>
/// Kutu ile bulut <b>tek fiziksel şema ve tek migration seti</b> kullanır (bkz. ADR.md); paket
/// bu yüzden şema sürümünü taşır ve kutu kendi sürümüyle karşılaştırır. Uyuşmuyorsa import
/// <b>başlamadan</b> reddedilir ve yerel veri değişmez (kabul kriteri 8).
/// </para>
///
/// <para>
/// Arayüz Domain'de, EF'e bağlı gerçeklemesi <c>Restaurant.Sync.EntityFrameworkCore</c>'da:
/// uygulama katmanının migration geçmişini okumak için EF context'ine bakması, katman sınırını
/// tek bir sürüm dizesi uğruna delmek olurdu.
/// </para>
/// </summary>
public interface IBootstrapSchemaVersionProvider
{
    Task<string> GetAsync();
}

public static class BootstrapSchemaVersion
{
    /// <summary>
    /// Migration geçmişi okunamadığında kullanılan değer (ör. testlerde <c>EnsureCreated</c> ile
    /// kurulan SQLite). Kutu tarafı bunu KENDİ değeriyle karşılaştırır; iki taraf da "bilinmiyor"
    /// diyorsa kontrol geçer. Yanlış bir sürüm uydurmaktan iyidir.
    /// </summary>
    public const string Unknown = "unknown";
}
