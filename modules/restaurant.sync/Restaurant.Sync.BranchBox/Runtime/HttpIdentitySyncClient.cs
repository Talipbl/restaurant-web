using Microsoft.Extensions.Options;
using Restaurant.Devices.Identity;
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
    /// <summary>bkz. REST-297 - kimlik snapshot'ını buluttan çeker.</summary>
    public interface IIdentitySyncClient
    {
        Task<IdentitySnapshotDto> FetchAsync(DateTime? since, CancellationToken cancellationToken = default);

        Task<IdentitySnapshotDto> FetchAsync(DateTime? since, Guid? feedGeneration,
            long? afterSequence, CancellationToken cancellationToken = default)
            => FetchAsync(since, cancellationToken);
    }

    /// <summary>
    /// Katalog istemcisiyle aynı sözleşme: POST, gövdede sır, kullanıcı oturumu yok. Kimlik her
    /// çağrıda kalıcı depodan okunur; anlık kopya tutulsaydı provizyon aynı süreçte tamamlandığında
    /// kanal kendiliğinden devreye giremezdi.
    /// </summary>
    public class HttpIdentitySyncClient : IIdentitySyncClient, ITransientDependency
    {
        public const string HttpClientName = "IdentitySync";

        private readonly IHttpClientFactory _httpClientFactory;
        private readonly IdentitySyncOptions _options;
        private readonly IBranchBoxIdentityStore _identityStore;

        public HttpIdentitySyncClient(
            IHttpClientFactory httpClientFactory,
            IOptions<IdentitySyncOptions> options,
            IBranchBoxIdentityStore identityStore)
        {
            _httpClientFactory = httpClientFactory;
            _options = options.Value;
            _identityStore = identityStore;
        }

        public async Task<IdentitySnapshotDto> FetchAsync(
            DateTime? since,
            CancellationToken cancellationToken = default)
            => await FetchAsync(since, null, null, cancellationToken);

        public async Task<IdentitySnapshotDto> FetchAsync(
            DateTime? since,
            Guid? feedGeneration,
            long? afterSequence,
            CancellationToken cancellationToken = default)
        {
            if (!_options.IsConfigured)
            {
                throw new BusinessException(SyncErrorCodes.IdentitySyncRejected)
                    .WithData("Reason", "IdentitySync yapılandırılmamış");
            }

            var identity = await _identityStore.ReadAsync(cancellationToken);
            if (identity == null || identity.IsRevoked || string.IsNullOrWhiteSpace(identity.Credential))
            {
                throw new BusinessException(SyncErrorCodes.IdentitySyncRejected)
                    .WithData("Reason", "BranchBox kimliği provizyonlanmamış veya iptal edilmiş");
            }

            var client = _httpClientFactory.CreateClient(HttpClientName);
            client.Timeout = _options.RequestTimeout;

            var request = new IdentitySyncRequestDto
            {
                BoxId = identity.BoxId,
                Credential = identity.Credential,
                Since = since,
                FeedGeneration = feedGeneration,
                AfterSequence = afterSequence
            };

            var response = await client.PostAsJsonAsync(BuildUri(), request, cancellationToken);

            // Ağ/sunucu hatası istisnadır: kutu bunu "bulut erişilemez" olarak işler ve elindeki
            // son bilinen kullanıcı listesiyle çalışmaya devam eder. "Tanınmıyorum" ise
            // 200 + Accepted=false ile gelir ve bambaşka bir durumdur.
            response.EnsureSuccessStatusCode();

            var snapshot = await response.Content.ReadFromJsonAsync<IdentitySnapshotDto>(
                cancellationToken: cancellationToken);

            if (snapshot == null)
            {
                throw new BusinessException(SyncErrorCodes.IdentitySyncRejected)
                    .WithData("Reason", "Bulut boş yanıt döndü");
            }

            return snapshot;
        }

        private Uri BuildUri()
        {
            var baseUri = new Uri(_options.CloudBaseUrl!.TrimEnd('/') + "/");

            return new Uri(baseUri, "api/sync/identity");
        }
    }
}
