using Restaurant.Sync.Dtos;
using System.Threading;
using System.Threading.Tasks;

namespace Restaurant.Sync.Bootstrap;

/// <summary>
/// bkz. REST-319 - kutunun başlangıç paketini buluttan çektiği sözleşme.
///
/// <para>
/// İstemci <b>yalnız taşır</b>: doğrulama (özet, kapsam, sürüm) çağıranın işidir. Bu ayrım
/// bilinçli — doğrulamayı istemciye koymak, testte istemciyi taklit eden her senaryonun
/// doğrulamayı da atlaması demek olurdu.
/// </para>
/// </summary>
public interface IBootstrapClient
{
    Task<BranchBootstrapManifestDto> GetManifestAsync(CancellationToken cancellationToken = default);

    Task<BootstrapChunkDto> GetChunkAsync(
        System.Guid packageId,
        string sectionName,
        int chunkIndex,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// bkz. REST-319 Faz 6 - "paketi uyguladım" raporu. Kutu yalnız ne uyguladığını söyler;
    /// <c>Ready</c> kararını bulut verir (bkz. <c>BranchBootstrapAppService.CompleteAsync</c>).
    /// </summary>
    Task<BootstrapCompletionResultDto> ReportCompletionAsync(
        BootstrapCompletionDto completion,
        CancellationToken cancellationToken = default);
}
