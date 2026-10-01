using Microsoft.Extensions.Options;
using Restaurant.Devices.Certificates.Acme;
using System;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using Volo.Abp.DependencyInjection;

namespace Restaurant.Devices.Certificates.Cloudflare
{
    /// <summary>
    /// bkz. REST-331 Faz 4 - Cloudflare DNS API'si: kutu adının A kaydı ve ACME'nin TXT kaydı.
    ///
    /// <para>
    /// A kaydı <b>proxy'siz</b> yazılır (<c>proxied=false</c>): değer özel bir LAN adresidir,
    /// Cloudflare'in kenar sunucusu ona ulaşamaz; proxy'li kayıt terminallere Cloudflare'in
    /// adresini döndürürdü.
    /// </para>
    /// </summary>
    [ExposeServices(typeof(IBranchBoxLanDnsPublisher), typeof(IAcmeDnsChallengeHandler), IncludeSelf = true)]
    [Dependency(ReplaceServices = true)]
    public class CloudflareDnsClient : IBranchBoxLanDnsPublisher, IAcmeDnsChallengeHandler, ITransientDependency
    {
        public const string HttpClientName = "BranchBoxCloudflare";

        private readonly IHttpClientFactory _httpClientFactory;
        private readonly BranchBoxCloudflareOptions _options;

        public CloudflareDnsClient(IHttpClientFactory httpClientFactory, IOptions<BranchBoxCloudflareOptions> options)
        {
            _httpClientFactory = httpClientFactory;
            _options = options.Value;
        }

        public async Task PublishAsync(string hostName, IPAddress lanAddress, CancellationToken cancellationToken)
        {
            EnsureConfigured();

            var existing = await FindRecordIdsAsync("A", hostName, cancellationToken);
            var record = new JsonObject
            {
                ["type"] = "A",
                ["name"] = hostName,
                ["content"] = lanAddress.ToString(),
                ["ttl"] = _options.ARecordTtlSeconds,
                ["proxied"] = false,
                ["comment"] = "BranchBox LAN (REST-331)"
            };

            if (existing.Length == 0)
            {
                await SendAsync(HttpMethod.Post, ZonePath("dns_records"), record, cancellationToken);
                return;
            }

            await SendAsync(HttpMethod.Put, ZonePath("dns_records/" + existing[0]), record, cancellationToken);

            // Aynı ada birden fazla A kaydı terminalleri rastgele adrese gönderirdi; fazlası silinir.
            foreach (var extra in existing.Skip(1))
            {
                await SendAsync(HttpMethod.Delete, ZonePath("dns_records/" + extra), null, cancellationToken);
            }
        }

        public async Task<string> SetTxtAsync(string recordName, string value, CancellationToken cancellationToken)
        {
            EnsureConfigured();

            var result = await SendAsync(HttpMethod.Post, ZonePath("dns_records"), new JsonObject
            {
                ["type"] = "TXT",
                ["name"] = recordName,
                ["content"] = value,
                ["ttl"] = 60
            }, cancellationToken);

            return (string?)result?["id"] ?? throw new CloudflareApiException("Kayıt kimliği dönmedi.", 200);
        }

        public async Task RemoveTxtAsync(string handle, CancellationToken cancellationToken)
        {
            await SendAsync(HttpMethod.Delete, ZonePath("dns_records/" + handle), null, cancellationToken);
        }

        private async Task<string[]> FindRecordIdsAsync(string type, string name, CancellationToken cancellationToken)
        {
            var result = await SendAsync(
                HttpMethod.Get,
                ZonePath($"dns_records?type={type}&name={Uri.EscapeDataString(name)}"),
                null,
                cancellationToken);

            return result?.AsArray().Select(x => (string)x!["id"]!).ToArray() ?? Array.Empty<string>();
        }

        private async Task<JsonNode?> SendAsync(HttpMethod method, string path, JsonObject? body, CancellationToken cancellationToken)
        {
            var client = _httpClientFactory.CreateClient(HttpClientName);

            using var request = new HttpRequestMessage(method, new Uri(new Uri(_options.BaseUrl), path));
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _options.ApiToken);
            if (body != null)
            {
                request.Content = new StringContent(body.ToJsonString(), Encoding.UTF8, "application/json");
            }

            using var response = await client.SendAsync(request, cancellationToken);
            var text = await response.Content.ReadAsStringAsync(cancellationToken);

            JsonNode? envelope = null;
            try
            {
                envelope = JsonNode.Parse(text);
            }
            catch (System.Text.Json.JsonException)
            {
                // Zarf değil (ör. vekil hata sayfası); durum kodu yeterli.
            }

            if (!response.IsSuccessStatusCode || envelope?["success"]?.GetValue<bool>() != true)
            {
                var errors = envelope?["errors"]?.AsArray()
                    .Select(x => $"{x?["code"]}: {x?["message"]}");
                throw new CloudflareApiException(
                    errors != null ? string.Join("; ", errors) : "Beklenmeyen cevap.", (int)response.StatusCode);
            }

            return envelope["result"];
        }

        private string ZonePath(string relative) => $"zones/{_options.ZoneId}/{relative}";

        private void EnsureConfigured()
        {
            if (!_options.IsConfigured)
            {
                throw new BranchBoxCertificateIssueException(
                    BranchBoxCertificateErrorCodes.IssuerNotConfigured, isPermanent: false,
                    "Cloudflare yapılandırılmamış.");
            }
        }
    }

    public class CloudflareApiException : Exception
    {
        public CloudflareApiException(string message, int statusCode)
            : base($"Cloudflare {statusCode}: {message}")
        {
            StatusCode = statusCode;
        }

        public int StatusCode { get; }
    }
}
