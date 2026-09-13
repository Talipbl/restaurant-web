using Microsoft.Extensions.Options;
using Restaurant.Devices.Identity;
using Restaurant.Sync.Configuration;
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
    /// bkz. REST-326 - yapılandırma snapshot'ını buluttan HTTP ile çeker.
    ///
    /// Katalog istemcisiyle aynı sözleşme: <b>POST</b> (sır gövdede gider, query string'e
    /// konmaz) ve kullanıcı oturumu YOK (çalınan bir kutuda parola materyali bulunmaz).
    /// </summary>
    public class HttpConfigurationSyncClient : IConfigurationSyncClient, ITransientDependency
    {
        public const string HttpClientName = "ConfigurationSync";

        private readonly IHttpClientFactory _httpClientFactory;
        private readonly ConfigurationSyncOptions _options;
        private readonly IBranchBoxIdentityStore _identityStore;

        public HttpConfigurationSyncClient(
            IHttpClientFactory httpClientFactory,
            IOptions<ConfigurationSyncOptions> options,
            IBranchBoxIdentityStore identityStore)
        {
            _httpClientFactory = httpClientFactory;
            _options = options.Value;
            _identityStore = identityStore;
        }

        public async Task<ConfigurationSnapshotDto> FetchAsync(
            string? knownHash, CancellationToken cancellationToken = default)
        {
            if (!_options.IsConfigured)
            {
                throw new BusinessException(SyncErrorCodes.ConfigurationSyncRejected)
                    .WithData("Reason", "ConfigurationSync yapılandırılmamış");
            }

            var identity = await _identityStore.ReadAsync(cancellationToken);
            if (identity == null || identity.IsRevoked || string.IsNullOrWhiteSpace(identity.Credential))
            {
                throw new BusinessException(SyncErrorCodes.ConfigurationSyncRejected)
                    .WithData("Reason", "BranchBox kimliği provizyonlanmamış veya iptal edilmiş");
            }

            var client = _httpClientFactory.CreateClient(HttpClientName);
            client.Timeout = _options.RequestTimeout;

            var request = new ConfigurationSyncRequestDto
            {
                BoxId = identity.BoxId,
                Credential = identity.Credential,
                ProtocolVersion = ConfigurationSyncConsts.ProtocolVersion,
                KnownHash = knownHash
            };

            var response = await client.PostAsJsonAsync(BuildUri(), request, cancellationToken);

            // Ağ/sunucu hatası istisnadır: kutu bunu "bulut şu an erişilemez" olarak işler.
            // "Tanınmıyorum" ise 200 + Accepted=false ile gelir ve farklı bir durumdur.
            response.EnsureSuccessStatusCode();

            var snapshot = await response.Content.ReadFromJsonAsync<ConfigurationSnapshotDto>(
                cancellationToken: cancellationToken);

            if (snapshot == null)
            {
                throw new BusinessException(SyncErrorCodes.ConfigurationSyncRejected)
                    .WithData("Reason", "Bulut boş yanıt döndü");
            }

            return snapshot;
        }

        private Uri BuildUri()
        {
            var baseUri = new Uri(_options.CloudBaseUrl!.TrimEnd('/') + "/");

            return new Uri(baseUri, "api/sync/configuration");
        }
    }
}
