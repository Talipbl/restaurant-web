using Microsoft.Extensions.Options;
using Restaurant.Devices.Identity;
using Restaurant.Sync.Dtos;
using System;
using System.IO;
using System.Net.Http;
using System.Net.Http.Json;
using System.Threading;
using System.Threading.Tasks;
using Volo.Abp.DependencyInjection;

namespace Restaurant.Sync.Bootstrap;

/// <summary>
/// bkz. REST-319 Faz 6 - başlangıç paketinin bulut ucuyla konuşan istemci.
///
/// <para>
/// Kimlik sırrı her çağrıda kalıcı depodan okunur (kimlik kanalıyla aynı gerekçe): kutu aynı
/// süreç içinde provizyonlanabiliyor ve anlık kopya tutan bir istemci o durumda kendiliğinden
/// devreye giremezdi.
/// </para>
///
/// <para>
/// İstemci <b>yalnız taşır</b>: özet, kapsam ve sürüm doğrulaması çağıranın işidir
/// (bkz. <see cref="IBootstrapClient"/>). Hata yönetimi de bilinçli olarak burada değil:
/// HTTP hatası istisna olarak yukarı çıkar ve döngü onu "bulut erişilemez" diye işler.
/// </para>
/// </summary>
public class HttpBootstrapClient : IBootstrapClient, ITransientDependency
{
    public const string HttpClientName = "BootstrapSync";

    private readonly IHttpClientFactory _httpClientFactory;
    private readonly BootstrapSyncOptions _options;
    private readonly IBranchBoxIdentityStore _identityStore;

    public HttpBootstrapClient(
        IHttpClientFactory httpClientFactory,
        IOptions<BootstrapSyncOptions> options,
        IBranchBoxIdentityStore identityStore)
    {
        _httpClientFactory = httpClientFactory;
        _options = options.Value;
        _identityStore = identityStore;
    }

    public async Task<BranchBootstrapManifestDto> GetManifestAsync(CancellationToken cancellationToken = default)
    {
        var identity = await ReadIdentityAsync(cancellationToken);

        return await PostAsync<BootstrapPackageRequestDto, BranchBootstrapManifestDto>(
            "manifest",
            new BootstrapPackageRequestDto { BoxId = identity.BoxId, Credential = identity.Credential },
            cancellationToken);
    }

    public async Task<BootstrapChunkDto> GetChunkAsync(
        Guid packageId,
        string sectionName,
        int chunkIndex,
        CancellationToken cancellationToken = default)
    {
        var identity = await ReadIdentityAsync(cancellationToken);

        return await PostAsync<BootstrapChunkRequestDto, BootstrapChunkDto>(
            "chunk",
            new BootstrapChunkRequestDto
            {
                BoxId = identity.BoxId,
                Credential = identity.Credential,
                PackageId = packageId,
                SectionName = sectionName,
                ChunkIndex = chunkIndex
            },
            cancellationToken);
    }

    public async Task<BootstrapCompletionResultDto> ReportCompletionAsync(
        BootstrapCompletionDto completion,
        CancellationToken cancellationToken = default)
    {
        var identity = await ReadIdentityAsync(cancellationToken);

        // Kimlik çağrı anında yeniden yazılıyor: raporu üreten kod kimliği dakikalar önce okumuş
        // olabilir ve sır bu arada yenilenmiş olabilir.
        completion.BoxId = identity.BoxId;
        completion.Credential = identity.Credential;

        return await PostAsync<BootstrapCompletionDto, BootstrapCompletionResultDto>(
            "complete", completion, cancellationToken);
    }

    private async Task<BranchBoxIdentity> ReadIdentityAsync(CancellationToken cancellationToken)
    {
        var identity = await _identityStore.ReadAsync(cancellationToken);

        if (identity == null || identity.IsRevoked || string.IsNullOrWhiteSpace(identity.Credential))
        {
            throw new InvalidOperationException(
                "BranchBox kimliği provizyonlanmamış veya iptal edilmiş; başlangıç paketi indirilemez.");
        }

        return identity;
    }

    private async Task<TResponse> PostAsync<TRequest, TResponse>(
        string relativePath,
        TRequest request,
        CancellationToken cancellationToken)
    {
        if (!_options.IsConfigured)
        {
            throw new InvalidOperationException("Başlangıç aktarımı yapılandırılmamış (CloudBaseUrl).");
        }

        var client = _httpClientFactory.CreateClient(HttpClientName);
        client.Timeout = _options.RequestTimeout;

        var baseUri = new Uri(_options.CloudBaseUrl!.TrimEnd('/') + "/");

        // POST: istek kutunun kimlik sırrını taşıyor ve query string'e konan sır erişim
        // loglarına düz metin yazılır (bulut ucu da bu yüzden POST).
        using var response = await client.PostAsJsonAsync(
            new Uri(baseUri, "api/sync/bootstrap/" + relativePath), request, cancellationToken);

        response.EnsureSuccessStatusCode();

        return await response.Content.ReadFromJsonAsync<TResponse>(cancellationToken: cancellationToken)
               ?? throw new InvalidDataException("Bulut boş yanıt döndürdü.");
    }
}
