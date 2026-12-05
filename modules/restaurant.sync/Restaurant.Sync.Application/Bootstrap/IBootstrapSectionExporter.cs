using System;
using System.IO;
using System.Threading.Tasks;
using Volo.Abp.BlobStoring;

namespace Restaurant.Sync.Bootstrap;

/// <summary>
/// Başlangıç paketinin chunk'larının durduğu blob container'ı.
///
/// <para>
/// Paket veritabanı satırında DEĞİL burada durur: bir yıllık sipariş ve stok geçmişi tek bir
/// alana sığmaz. Satır yalnız manifesti — sayılar ve özetler — tutar.
/// </para>
/// </summary>
[BlobContainerName("branch-bootstrap-packages")]
public class BootstrapPackageContainer
{
}

/// <summary>
/// Bir bölümü üreten sağlayıcı. Her bölüm kendi sorgusunu ve kapsam filtresini
/// bilir; motor yalnız sırayı, sıkıştırmayı, özetlemeyi ve chunk'lamayı yapar.
///
/// <para>
/// Sağlayıcının tek ve devredilemez sorumluluğu <b>kapsam</b>tır: dönen her kayıt
/// <see cref="BootstrapExportContext.OrganizationUnitId"/> şubesine ve
/// <see cref="BootstrapExportContext.TenantId"/> kiracısına ait olmak zorundadır. Global query
/// filtresi olmayan tiplerde (kapsam matrisinde <c>Manual</c>) filtre elle yazılır ve negatif
/// izolasyon testi zorunludur — kiracı/şube sınırını delen her bulgu P0'dır.
/// </para>
/// </summary>
public interface IBootstrapSectionExporter
{
    /// <summary>
    /// Ürettiği bölümün adı; <c>BootstrapSectionRegistry</c>'deki bölüm adıyla birebir aynı
    /// olmalıdır. Motor sağlayıcıları buna göre eşler.
    /// </summary>
    string SectionName { get; }

    Task<BootstrapSectionPayload> ExportAsync(BootstrapExportContext context);

    /// <summary>
    /// Bölümü başlangıç paketinin biçiminde, kök grup akışı olarak <paramref name="output"/>'a yazar
    /// (<see cref="BootstrapRootGroupStream"/>): her satır bir kök kayıt ve ona bağlı bütün kayıtlar.
    /// Kapsam <see cref="ExportAsync"/> ile aynıdır. Dönen değer okunan kayıt sayısıdır (kökler +
    /// bağlı satırlar); içerikten ayrı sayılır, kutu ikisini karşılaştırır.
    /// </summary>
    Task<long> ExportForPackageAsync(BootstrapExportContext context, Stream output);
}

/// <summary>
/// Bir bölüm üretilirken geçerli olan kapsam ve zaman sınırları.
/// </summary>
public sealed record BootstrapExportContext(
    Guid PackageId,
    Guid BranchBoxId,
    Guid? TenantId,
    Guid OrganizationUnitId,
    DateTime BaselineWatermark,
    DateTime? HistoryCutoffUtc);

/// <summary>
/// Bir bölümün ham (sıkıştırılmamış) içeriği ve kayıt sayısı.
///
/// <para>
/// Sayı, içerikten türetilmez ve türetilmemelidir: kutu bu sayıyı uyguladığı satır sayısıyla
/// karşılaştırarak bölümün eksiksiz uygulandığını doğrular. İkisini aynı
/// yerden türetmek, doğrulamayı kendi kendini onaylayan bir işleme çevirirdi.
/// </para>
/// </summary>
public sealed record BootstrapSectionPayload(long RecordCount, byte[] Content);
