using Restaurant.Sync.Dtos;
using Restaurant.Sync.Entities;
using System.Linq;

namespace Restaurant.Sync.Bootstrap
{
    /// <summary>
    /// Manifest eşlemesinin tek yeri.
    ///
    /// <para>
    /// Manifesti hem kutu (indirme) hem host (paket üretimi) alır ve ikisi AYRI uygulama
    /// servisidir. Eşlemeyi kopyalamak, bir gün yalnız bir tarafa eklenen bir alan yüzünden
    /// kutunun doğruladığı manifestle host'un gördüğü manifestin ayrışması demek olurdu —
    /// üstelik ayrışma ancak sahada, doğrulama başarısız olunca görülürdü.
    /// </para>
    /// </summary>
    public static class BootstrapManifestMapper
    {
        public static BranchBootstrapManifestDto Map(BranchBootstrapPackage package)
        {
            return new BranchBootstrapManifestDto
            {
                PackageId = package.Id,
                BranchBoxId = package.BranchBoxId,
                TenantId = package.TenantId,
                OrganizationUnitId = package.OrganizationUnitId,
                ProtocolVersion = package.ProtocolVersion,
                MinReaderProtocolVersion = System.Math.Min(package.ProtocolVersion, BootstrapProtocol.MinReaderVersion),
                SchemaVersion = package.SchemaVersion,
                BaselineWatermark = package.BaselineWatermark,
                FinalWatermark = package.FinalWatermark ?? package.BaselineWatermark,
                CreatedAt = package.CreationTime,
                ExpiresAt = package.ExpiresAt,
                Compression = package.Compression,
                Status = package.Status,
                Sections = package.Sections
                    .OrderBy(x => x.Sequence)
                    .Select(x => new BranchBootstrapSectionManifestDto
                    {
                        Name = x.Name,
                        Sequence = x.Sequence,
                        AtomicGroup = x.AtomicGroup,
                        IsRequired = x.IsRequired,
                        RecordCount = x.RecordCount,
                        ByteSize = x.ByteSize,
                        Sha256 = x.Sha256,
                        ChunkCount = x.ChunkCount,
                        HistoryCutoffUtc = x.HistoryCutoffUtc
                    })
                    .ToList()
            };
        }
    }
}
