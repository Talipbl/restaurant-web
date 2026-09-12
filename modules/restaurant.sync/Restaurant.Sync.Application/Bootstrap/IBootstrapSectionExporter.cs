using System;
using System.Threading.Tasks;
using Volo.Abp.BlobStoring;

namespace Restaurant.Sync.Bootstrap;

/// <summary>
/// bkz. REST-319 - başlangıç paketinin chunk'larının durduğu blob container'ı.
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
/// bkz. REST-319 - bir bölümü üreten sağlayıcı. Her bölüm kendi sorgusunu ve kapsam filtresini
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
}

/// <summary>
/// bkz. REST-319 - bir bölüm üretilirken geçerli olan kapsam ve zaman sınırları.
/// </summary>
public sealed record BootstrapExportContext(
    Guid PackageId,
    Guid BranchBoxId,
    Guid? TenantId,
    Guid OrganizationUnitId,
    DateTime BaselineWatermark,
    DateTime? HistoryCutoffUtc);

/// <summary>
/// bkz. REST-319 - bir bölümün ham (sıkıştırılmamış) içeriği ve kayıt sayısı.
///
/// <para>
/// Sayı, içerikten türetilmez ve türetilmemelidir: kutu bu sayıyı uyguladığı satır sayısıyla
/// karşılaştırarak bölümün eksiksiz uygulandığını doğrular (kabul kriteri 10). İkisini aynı
/// yerden türetmek, doğrulamayı kendi kendini onaylayan bir işleme çevirirdi.
/// </para>
/// </summary>
public sealed record BootstrapSectionPayload(long RecordCount, byte[] Content);
