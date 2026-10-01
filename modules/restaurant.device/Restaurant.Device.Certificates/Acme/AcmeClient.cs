using System;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;

namespace Restaurant.Devices.Certificates.Acme
{
    /// <summary>DNS-01 meydan okumasının TXT kaydını yazan/silen taraf.</summary>
    public interface IAcmeDnsChallengeHandler
    {
        /// <returns>Kaydı silmek için tutamaç.</returns>
        Task<string> SetTxtAsync(string recordName, string value, CancellationToken cancellationToken);

        Task RemoveTxtAsync(string handle, CancellationToken cancellationToken);
    }

    /// <summary>ACME sunucusunun döndürdüğü problem belgesi (RFC 8555 §6.7).</summary>
    public class AcmeProblemException : Exception
    {
        public const string ErrorPrefix = "urn:ietf:params:acme:error:";

        public AcmeProblemException(string? type, string? detail, int statusCode)
            : base($"ACME {statusCode} {type}: {detail}")
        {
            Type = type;
            Detail = detail;
            StatusCode = statusCode;
        }

        public string? Type { get; }

        public string? Detail { get; }

        public int StatusCode { get; }

        /// <summary><c>urn:ietf:params:acme:error:</c> önekinden sonraki kısa ad (ör. <c>rateLimited</c>).</summary>
        public string? ShortType =>
            Type != null && Type.StartsWith(ErrorPrefix, StringComparison.Ordinal) ? Type[ErrorPrefix.Length..] : Type;
    }

    /// <summary>Zamanlama; testler beklemeyi sıfırlar.</summary>
    public sealed record AcmeTimings(TimeSpan PropagationDelay, TimeSpan PollInterval, TimeSpan PollTimeout);

    /// <summary>
    /// bkz. REST-331 Faz 4 - RFC 8555 istemcisinin bu iş için gereken alt kümesi: tek DNS adı,
    /// dns-01 meydan okuması, dışarıda üretilmiş CSR. Hesap anahtarı ES256'dır.
    ///
    /// <para>
    /// Örnek iş parçacığı güvenli DEĞİLDİR (nonce durumu taşır); her verme kendi örneğini kullanır.
    /// Hesap URL'i her seferinde <c>newAccount</c> ile alınır — aynı anahtarla çağrı mevcut hesabı
    /// döndürür, yeni hesap açmaz; önbellek tutmamak birden çok bulut örneğinde tutarsızlığı önler.
    /// </para>
    /// </summary>
    public sealed class AcmeClient
    {
        private const string JoseContentType = "application/jose+json";

        private readonly HttpClient _http;
        private readonly ECDsa _accountKey;
        private readonly string _directoryUrl;
        private readonly string? _contactEmail;
        private readonly Func<TimeSpan, CancellationToken, Task> _delay;

        private JsonObject? _directory;
        private string? _nonce;
        private string? _accountUrl;

        public AcmeClient(
            HttpClient http,
            ECDsa accountKey,
            string directoryUrl,
            string? contactEmail,
            Func<TimeSpan, CancellationToken, Task>? delay = null)
        {
            if (accountKey.KeySize != 256)
            {
                throw new ArgumentException("ACME hesap anahtarı ECDSA P-256 olmalı.", nameof(accountKey));
            }

            _http = http;
            _accountKey = accountKey;
            _directoryUrl = directoryUrl;
            _contactEmail = contactEmail;
            _delay = delay ?? Task.Delay;
        }

        /// <summary>
        /// Adı doğrulatır, CSR'ı sonuçlandırır ve zinciri (PEM, yaprak başta) döndürür. TXT kaydı
        /// her durumda (başarı, hata, iptal) silinir.
        /// </summary>
        public async Task<string> IssueAsync(
            string hostName,
            byte[] csrDer,
            IAcmeDnsChallengeHandler dns,
            AcmeTimings timings,
            CancellationToken cancellationToken)
        {
            await EnsureAccountAsync(cancellationToken);

            using var orderResponse = await PostAsync(
                await GetDirectoryUrlAsync("newOrder", cancellationToken),
                new JsonObject
                {
                    ["identifiers"] = new JsonArray(new JsonObject { ["type"] = "dns", ["value"] = hostName })
                },
                useJwk: false,
                cancellationToken);

            var orderUrl = orderResponse.Headers.Location?.ToString()
                           ?? throw new AcmeProblemException(null, "Sipariş URL'i dönmedi.", (int)orderResponse.StatusCode);
            var order = await ReadJsonAsync(orderResponse, cancellationToken);

            foreach (var authorizationUrl in order["authorizations"]!.AsArray().Select(x => x!.GetValue<string>()))
            {
                await AuthorizeAsync(authorizationUrl, hostName, dns, timings, cancellationToken);
            }

            order = await PollAsync(orderUrl, status => status is "ready" or "valid", timings, cancellationToken);

            if ((string?)order["status"] == "ready")
            {
                using var finalizeResponse = await PostAsync(
                    (string)order["finalize"]!,
                    new JsonObject { ["csr"] = Base64Url(csrDer) },
                    useJwk: false,
                    cancellationToken);

                order = await PollAsync(orderUrl, status => status == "valid", timings, cancellationToken);
            }

            var certificateUrl = (string?)order["certificate"]
                                 ?? throw new AcmeProblemException(null, "Sertifika URL'i dönmedi.", 200);

            using var certificateResponse = await PostAsync(
                certificateUrl, payload: null, useJwk: false, cancellationToken, accept: "application/pem-certificate-chain");

            return await certificateResponse.Content.ReadAsStringAsync(cancellationToken);
        }

        /// <summary>RFC 7638 JWK parmak izi (base64url); anahtar yetkilendirmesinin ikinci yarısı.</summary>
        public string GetJwkThumbprint()
        {
            // Üyeler sözlük sırasıyla ve boşluksuz olmalı (RFC 7638 §3).
            var p = _accountKey.ExportParameters(false);
            var canonical = "{\"crv\":\"P-256\",\"kty\":\"EC\",\"x\":\"" + Base64Url(p.Q.X!) +
                            "\",\"y\":\"" + Base64Url(p.Q.Y!) + "\"}";
            return Base64Url(SHA256.HashData(Encoding.UTF8.GetBytes(canonical)));
        }

        /// <summary>dns-01 TXT değeri: base64url(SHA-256(token + "." + parmak izi)).</summary>
        public string GetDnsChallengeValue(string token) =>
            Base64Url(SHA256.HashData(Encoding.ASCII.GetBytes(token + "." + GetJwkThumbprint())));

        private async Task AuthorizeAsync(
            string authorizationUrl,
            string hostName,
            IAcmeDnsChallengeHandler dns,
            AcmeTimings timings,
            CancellationToken cancellationToken)
        {
            var authorization = await PostAsGetJsonAsync(authorizationUrl, cancellationToken);
            if ((string?)authorization["status"] == "valid")
            {
                // Hesap bu adı yakın zamanda doğrulatmış (otorite yetkilendirmeyi yeniden kullanır).
                return;
            }

            var challenge = authorization["challenges"]!.AsArray()
                                .Select(x => x!.AsObject())
                                .FirstOrDefault(x => (string?)x["type"] == "dns-01")
                            ?? throw new AcmeProblemException(null, "dns-01 meydan okuması sunulmadı.", 200);

            var handle = await dns.SetTxtAsync(
                "_acme-challenge." + hostName, GetDnsChallengeValue((string)challenge["token"]!), cancellationToken);

            try
            {
                await _delay(timings.PropagationDelay, cancellationToken);

                using (await PostAsync((string)challenge["url"]!, new JsonObject(), useJwk: false, cancellationToken))
                {
                }

                authorization = await PollAsync(
                    authorizationUrl, status => status == "valid", timings, cancellationToken);
            }
            finally
            {
                // İptal edilmiş olsa bile kayıt temizlenmeli; kalan TXT kayıtları bölgeyi kirletir.
                await dns.RemoveTxtAsync(handle, CancellationToken.None);
            }
        }

        /// <summary>
        /// Kaynağı hedef duruma gelene ya da <c>invalid</c> olana kadar yoklar. <c>invalid</c>
        /// sipariş/yetkilendirme kalıcıdır; hata meydan okumadan okunur.
        /// </summary>
        private async Task<JsonObject> PollAsync(
            string url,
            Func<string?, bool> done,
            AcmeTimings timings,
            CancellationToken cancellationToken)
        {
            var deadline = DateTime.UtcNow + timings.PollTimeout;
            while (true)
            {
                var resource = await PostAsGetJsonAsync(url, cancellationToken);
                var status = (string?)resource["status"];

                if (done(status))
                {
                    return resource;
                }

                if (status is "invalid" or "revoked" or "expired" or "deactivated")
                {
                    var error = resource["challenges"]?.AsArray()
                                    .Select(x => x?["error"])
                                    .FirstOrDefault(x => x != null)
                                ?? resource["error"];

                    throw new AcmeProblemException(
                        (string?)error?["type"] ?? AcmeProblemException.ErrorPrefix + status,
                        (string?)error?["detail"] ?? $"Kaynak {status} durumuna düştü.",
                        200);
                }

                if (DateTime.UtcNow >= deadline)
                {
                    throw new TimeoutException($"ACME kaynağı süre içinde sonuçlanmadı (durum: {status}).");
                }

                await _delay(timings.PollInterval, cancellationToken);
            }
        }

        private async Task EnsureAccountAsync(CancellationToken cancellationToken)
        {
            if (_accountUrl != null)
            {
                return;
            }

            var payload = new JsonObject { ["termsOfServiceAgreed"] = true };
            if (!string.IsNullOrWhiteSpace(_contactEmail))
            {
                payload["contact"] = new JsonArray("mailto:" + _contactEmail);
            }

            using var response = await PostAsync(
                await GetDirectoryUrlAsync("newAccount", cancellationToken), payload, useJwk: true, cancellationToken);

            _accountUrl = response.Headers.Location?.ToString()
                          ?? throw new AcmeProblemException(null, "Hesap URL'i dönmedi.", (int)response.StatusCode);
        }

        private async Task<string> GetDirectoryUrlAsync(string name, CancellationToken cancellationToken)
        {
            if (_directory == null)
            {
                using var response = await _http.GetAsync(_directoryUrl, cancellationToken);
                await EnsureSuccessAsync(response, cancellationToken);
                _directory = await ReadJsonAsync(response, cancellationToken);
            }

            return (string?)_directory[name]
                   ?? throw new AcmeProblemException(null, $"Dizinde '{name}' yok.", 200);
        }

        private async Task<string> TakeNonceAsync(CancellationToken cancellationToken)
        {
            if (_nonce != null)
            {
                var nonce = _nonce;
                _nonce = null;
                return nonce;
            }

            using var request = new HttpRequestMessage(HttpMethod.Head, await GetDirectoryUrlAsync("newNonce", cancellationToken));
            using var response = await _http.SendAsync(request, cancellationToken);
            return response.Headers.TryGetValues("Replay-Nonce", out var values)
                ? values.First()
                : throw new AcmeProblemException(null, "Nonce alınamadı.", (int)response.StatusCode);
        }

        private async Task<JsonObject> PostAsGetJsonAsync(string url, CancellationToken cancellationToken)
        {
            using var response = await PostAsync(url, payload: null, useJwk: false, cancellationToken);
            return await ReadJsonAsync(response, cancellationToken);
        }

        /// <summary>
        /// İmzalı POST. <paramref name="payload"/> null ise POST-as-GET (boş payload). Sunucu
        /// <c>badNonce</c> derse taze nonce ile BİR kez yeniden dener (RFC 8555 §6.5).
        /// </summary>
        private async Task<HttpResponseMessage> PostAsync(
            string url,
            JsonObject? payload,
            bool useJwk,
            CancellationToken cancellationToken,
            string? accept = null)
        {
            for (var attempt = 0; ; attempt++)
            {
                var body = Sign(url, await TakeNonceAsync(cancellationToken), payload, useJwk);

                using var request = new HttpRequestMessage(HttpMethod.Post, url);
                request.Content = new StringContent(body, Encoding.UTF8);
                // Karakter kümesi parametresi olmadan: bazı sunucular tam eşleşme bekler.
                request.Content.Headers.ContentType = new MediaTypeHeaderValue(JoseContentType);
                if (accept != null)
                {
                    request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue(accept));
                }

                var response = await _http.SendAsync(request, cancellationToken);
                if (response.Headers.TryGetValues("Replay-Nonce", out var nonces))
                {
                    _nonce = nonces.First();
                }

                if (response.IsSuccessStatusCode)
                {
                    return response;
                }

                var problem = await ReadProblemAsync(response, cancellationToken);
                response.Dispose();

                if (problem.ShortType == "badNonce" && attempt == 0)
                {
                    continue;
                }

                throw problem;
            }
        }

        private string Sign(string url, string nonce, JsonObject? payload, bool useJwk)
        {
            var header = new JsonObject
            {
                ["alg"] = "ES256",
                ["nonce"] = nonce,
                ["url"] = url
            };

            if (useJwk)
            {
                var p = _accountKey.ExportParameters(false);
                header["jwk"] = new JsonObject
                {
                    ["crv"] = "P-256",
                    ["kty"] = "EC",
                    ["x"] = Base64Url(p.Q.X!),
                    ["y"] = Base64Url(p.Q.Y!)
                };
            }
            else
            {
                header["kid"] = _accountUrl ?? throw new InvalidOperationException("ACME hesabı yok.");
            }

            var protectedPart = Base64Url(Encoding.UTF8.GetBytes(header.ToJsonString()));
            var payloadPart = payload == null ? string.Empty : Base64Url(Encoding.UTF8.GetBytes(payload.ToJsonString()));

            // .NET ECDsa varsayılan imza biçimi IEEE P1363 (r||s): JWS'in beklediği biçim budur (RFC 7518 §3.4).
            var signature = _accountKey.SignData(
                Encoding.ASCII.GetBytes(protectedPart + "." + payloadPart), HashAlgorithmName.SHA256);

            return new JsonObject
            {
                ["protected"] = protectedPart,
                ["payload"] = payloadPart,
                ["signature"] = Base64Url(signature)
            }.ToJsonString();
        }

        private static async Task EnsureSuccessAsync(HttpResponseMessage response, CancellationToken cancellationToken)
        {
            if (!response.IsSuccessStatusCode)
            {
                throw await ReadProblemAsync(response, cancellationToken);
            }
        }

        private static async Task<AcmeProblemException> ReadProblemAsync(HttpResponseMessage response, CancellationToken cancellationToken)
        {
            string? type = null;
            string? detail = null;
            try
            {
                var problem = JsonNode.Parse(await response.Content.ReadAsStringAsync(cancellationToken));
                type = (string?)problem?["type"];
                detail = (string?)problem?["detail"];
            }
            catch (JsonException)
            {
                // Problem belgesi değil; durum kodu yeterli.
            }

            return new AcmeProblemException(type, detail, (int)response.StatusCode);
        }

        private static async Task<JsonObject> ReadJsonAsync(HttpResponseMessage response, CancellationToken cancellationToken) =>
            JsonNode.Parse(await response.Content.ReadAsStringAsync(cancellationToken))?.AsObject()
            ?? throw new AcmeProblemException(null, "Boş cevap.", (int)response.StatusCode);

        public static string Base64Url(byte[] data) =>
            Convert.ToBase64String(data).TrimEnd('=').Replace('+', '-').Replace('/', '_');
    }
}
