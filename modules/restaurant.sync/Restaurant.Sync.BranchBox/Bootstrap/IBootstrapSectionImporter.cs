using System;
using System.Threading;
using System.Threading.Tasks;

namespace Restaurant.Sync.Bootstrap;

/// <summary>
/// bkz. REST-319 - bir bölümü kutunun veritabanına uygulayan sağlayıcı.
///
/// <para>
/// <b>Yazma EF seviyesinden yapılır, domain metotlarından değil</b> —
/// <c>CatalogSnapshotApplier</c> ile aynı gerekçe (ADR 2026-09-05): invariant'lar bulutta
/// zorlanır, kutuda ikinci kez zorlamak merkezde geçerli sayılmış bir kaydın şubede sessizce
/// reddedilmesine yol açar. Bootstrap'ta buna bir de <b>kimlik korunumu</b> ekleniyor: PK/GUID
/// değerleri, denetim alanları ve soft-delete durumu aynen yazılır, yeniden üretilmez.
/// </para>
///
/// <para>
/// <b>Atomiklik çağıranın sorumluluğu.</b> Importer commit ETMEZ; motor FK bağımlılık grubunu
/// tek transaction'da uygular. Bölümün yarısı uygulanmış bir veritabanı, doğrulamada
/// "tamamlandı" görünüp FK olarak yarım kalabilirdi.
/// </para>
/// </summary>
public interface IBootstrapSectionImporter
{
    /// <summary>
    /// Uyguladığı bölümün adı; manifestteki ve <c>BootstrapSectionRegistry</c>'deki adla birebir
    /// aynı olmalıdır.
    /// </summary>
    string SectionName { get; }

    /// <summary>
    /// Bölümü uygular ve <b>fiilen yazılan kayıt sayısını</b> döner. Bu sayı manifestteki sayıyla
    /// karşılaştırılır; tutmazsa koşu <c>Ready</c> veremez (kabul kriteri 10).
    /// </summary>
    Task<long> ImportAsync(
        BootstrapImportContext context,
        byte[] content,
        CancellationToken cancellationToken = default);
}

/// <summary>
/// bkz. REST-319 - bir bölüm uygulanırken geçerli olan kapsam bilgisi.
/// </summary>
public sealed record BootstrapImportContext(
    Guid RunId,
    Guid PackageId,
    Guid BranchBoxId,
    Guid? TenantId,
    Guid OrganizationUnitId);
