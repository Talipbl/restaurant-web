using System;

namespace Restaurant.Sync.Bootstrap;

/// <summary>
/// Kutunun başlangıç aktarımı döngüsünün ayarları.
///
/// <para>
/// Katalog ve kimlik kanallarından ayrı bir bölüm: bu döngü <b>bir kez</b> çalışır ve biter.
/// Aralıklar da o yüzden farklıdır — burada "tazelik" diye bir kavram yok, kutu ya aktarımı
/// tamamlamıştır ya da hâlâ satışa kapalıdır.
/// </para>
/// </summary>
public class BootstrapSyncOptions
{
    public const string SectionName = "BranchBox:Bootstrap";

    /// <summary>Kutunun bağlı olduğu kiracı; kutu yapılandırmasından gelir.</summary>
    public Guid? TenantId { get; set; }

    /// <summary>Kutunun şubesi; kutu yapılandırmasından gelir.</summary>
    public Guid OrganizationUnitId { get; set; }

    /// <summary>Bulut adresi. Boşsa kanal kapalıdır.</summary>
    public string? CloudBaseUrl { get; set; }

    /// <summary>
    /// Bulut henüz paket üretmemişken yeniden deneme aralığı. Yönetici geçişi başlatana kadar
    /// kutu burada bekler; sık sorması zararsız, geç sorması şube açılışını geciktirir.
    /// </summary>
    public TimeSpan PollInterval { get; set; } = TimeSpan.FromSeconds(30);

    /// <summary>Kalıcı kimlik henüz oluşmadığında yeniden kontrol süresi.</summary>
    public TimeSpan ProvisioningPollInterval { get; set; } = TimeSpan.FromSeconds(30);

    /// <summary>
    /// Aktarım bitip kutu <c>Ready</c> olduktan sonraki bekleme. Kutu artık yöneticinin
    /// aktivasyonunu bekliyor; aktivasyon heartbeat ile öğrenilir.
    /// </summary>
    public TimeSpan ReadyPollInterval { get; set; } = TimeSpan.FromMinutes(1);

    public TimeSpan BaseRetryDelay { get; set; } = TimeSpan.FromSeconds(30);

    public TimeSpan MaxRetryDelay { get; set; } = TimeSpan.FromMinutes(15);

    /// <summary>
    /// Paket indirme uzun sürebilir (bir yıllık geçmiş, 4 MB'lık chunk'lar); kimlik kanalının
    /// zaman aşımından bilerek uzun.
    /// </summary>
    public TimeSpan RequestTimeout { get; set; } = TimeSpan.FromMinutes(5);

    /// <summary>
    /// Kimlik kanalının bitmesi için azami tur. Kimlik pakete girmez; aktarımın
    /// "tamam" sayılması kimlik snapshot'ının SONUNA gelmesine bağlı ve her tur sayfa sınırı
    /// kadar ilerler. Sonsuz döngüye karşı üst sınır.
    /// </summary>
    public int MaxIdentityRounds { get; set; } = 50;

    /// <summary>
    /// Katalog kanalının tam snapshot'ı bitirmesi için azami tur. Bir katalog turu kendi sayfa
    /// sınırına ulaşırsa orkestratör kalan sayfalar için yeni tur açar.
    /// </summary>
    public int MaxCatalogRounds { get; set; } = 50;

    /// <summary>
    /// Bir partideki kök kayıt sayısı (<c>BranchBox:Bootstrap:PartitionSize</c>). Metin olarak
    /// bağlanır, sayıya <see cref="BootstrapPartitionSize.Resolve"/> çevirir: sayı tipli bir alana
    /// "abc" yazılınca bağlayıcı istisna atar ve aktarım hiç başlamazdı. Tanımsızsa varsayılan kullanılır.
    /// </summary>
    public string? PartitionSize { get; set; }

    /// <summary>
    /// Paket bölümlerinin indirildiği dizin (<see cref="BootstrapSectionStaging"/>). Kutu host'u
    /// <c>BranchBoxPaths.BootstrapStagingDirectory</c> ile doldurur; kurulumda <c>data/bootstrap</c>.
    /// </summary>
    public string? StagingDirectory { get; set; }

    public bool IsConfigured => !string.IsNullOrWhiteSpace(CloudBaseUrl);
}
