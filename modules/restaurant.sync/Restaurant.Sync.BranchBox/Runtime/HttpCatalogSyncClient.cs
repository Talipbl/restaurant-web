using Microsoft.Extensions.Options;
using Restaurant.Sync.Dtos;
using System;
using System.Net.Http;
using System.Net.Http.Json;
using System.Threading;
using System.Threading.Tasks;
using Volo.Abp;
using Volo.Abp.DependencyInjection;

namespace Restaurant.Sync.Runtime
{
    /// <summary>
    /// bkz. REST-296 - katalog snapshot'ını buluttan HTTP ile çeker.
    ///
    /// <b>POST kullanılıyor, GET değil:</b> istek kutunun kimlik sırrını taşıyor ve sır bir query
    /// string'e konursa sunucu erişim loglarına, ters vekil loglarına ve ara yığınlara düz metin
    /// olarak yazılır. Sır gövdede gider.
    ///
    /// Kimlik doğrulaması için kullanıcı oturumu YOK: kutu bir kullanıcı gibi giriş yapsaydı,
    /// çalınan bir kutunun elinde kullanıcı parolası materyali bulunurdu (bkz. ADR.md).
    /// </summary>
    public class HttpCatalogSyncClient : ICatalogSyncClient, ITransientDependency
    {
        public const string HttpClientName = "CatalogSync";

        private readonly IHttpClientFactory _httpClientFactory;
        private readonly CatalogSyncOptions _options;

        public HttpCatalogSyncClient(
            IHttpClientFactory httpClientFactory,
            IOptions<CatalogSyncOptions> options)
        {
            _httpClientFactory = httpClientFactory;
            _options = options.Value;
        }

        public async Task<CatalogSnapshotDto> FetchAsync(
            DateTime? since, CancellationToken cancellationToken = default)
        {
            if (!_options.IsConfigured)
            {
                throw new BusinessException(SyncErrorCodes.CatalogSyncRejected)
                    .WithData("Reason", "CatalogSync yapılandırılmamış");
            }

            var client = _httpClientFactory.CreateClient(HttpClientName);
            client.Timeout = _options.RequestTimeout;

            var request = new CatalogSyncRequestDto
            {
                BoxId = _options.BoxId!.Value,
                Credential = _options.Credential!,
                Since = since
            };

            var response = await client.PostAsJsonAsync(
                BuildUri(), request, cancellationToken);

            // Ağ/sunucu hatası istisnadır: kutu bunu "bulut şu an erişilemez" olarak işler ve
            // elindeki katalogla satmaya devam eder. "Tanınmıyorum" ise 200 + Accepted=false
            // ile gelir ve tamamen farklı bir durumdur.
            response.EnsureSuccessStatusCode();

            var snapshot = await response.Content.ReadFromJsonAsync<CatalogSnapshotDto>(
                cancellationToken: cancellationToken);

            if (snapshot == null)
            {
                throw new BusinessException(SyncErrorCodes.CatalogSyncRejected)
                    .WithData("Reason", "Bulut boş yanıt döndü");
            }

            return snapshot;
        }

        private Uri BuildUri()
        {
            var baseUri = new Uri(_options.CloudBaseUrl!.TrimEnd('/') + "/");

            return new Uri(baseUri, "api/sync/catalog");
        }
    }
}
