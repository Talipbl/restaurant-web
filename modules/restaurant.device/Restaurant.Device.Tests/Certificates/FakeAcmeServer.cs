using Restaurant.Devices.Certificates.Acme;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;

namespace Restaurant.Devices.Tests.Certificates;

/// <summary>
/// bkz. REST-331 Faz 4 - RFC 8555 sunucusunun istemcinin kullandığı alt kümesi. İstemciden
/// BAĞIMSIZ denetler: JWS imzası (jwk ya da kid'in anahtarıyla), nonce tek kullanımlık ve
/// sunucunun verdiği, <c>url</c> başlığı istek URL'iyle aynı, TXT değeri tel üzerinden gelen
/// JWK'dan hesaplananla aynı. İstemci bu denetimlerden birini yanlış yaparsa Let's Encrypt de reddeder.
/// </summary>
public sealed class FakeAcmeServer : HttpMessageHandler, IAcmeDnsChallengeHandler
{
    public const string Base = "https://acme.test/";
    public const string DirectoryUrl = Base + "directory";

    private readonly TestCertificateAuthority _authority;
    private readonly HashSet<string> _issuedNonces = new();
    private readonly Dictionary<string, string> _txtRecords = new();
    private int _nonceCounter;
    private int _txtCounter;
    private ECDsa? _accountKey;
    private string? _accountThumbprint;
    private string _authorizationStatus = "pending";
    private string _orderStatus = "pending";
    private string? _chain;
    private JsonObject? _authorizationError;

    public FakeAcmeServer(TestCertificateAuthority authority)
    {
        _authority = authority;
    }

    public string ExpectedHostName { get; set; } = "b-000000000000.box.test.local";

    /// <summary>Bir sonraki imzalı isteğe <c>badNonce</c> dön (istemci bir kez yeniden denemeli).</summary>
    public bool RejectNextNonce { get; set; }

    /// <summary>Doğrulama başarısız olsun (ör. TXT görünmedi).</summary>
    public bool FailValidation { get; set; }

    /// <summary>Yetkilendirme zaten geçerli (otorite yakın zamandaki doğrulamayı yeniden kullanır).</summary>
    public bool AuthorizationAlreadyValid { get; set; }

    public int AccountCreations { get; private set; }

    public List<string> Requests { get; } = new();

    public IReadOnlyDictionary<string, string> TxtRecords => _txtRecords;

    public int TxtRemovals { get; private set; }

    public Task<string> SetTxtAsync(string recordName, string value, CancellationToken cancellationToken)
    {
        var handle = "txt-" + ++_txtCounter;
        _txtRecords[handle] = recordName + "=" + value;
        return Task.FromResult(handle);
    }

    public Task RemoveTxtAsync(string handle, CancellationToken cancellationToken)
    {
        _txtRecords.Remove(handle);
        TxtRemovals++;
        return Task.CompletedTask;
    }

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var url = request.RequestUri!.ToString();
        Requests.Add(request.Method + " " + url[Base.Length..]);

        if (request.Method == HttpMethod.Get && url == DirectoryUrl)
        {
            return Json(HttpStatusCode.OK, new JsonObject
            {
                ["newNonce"] = Base + "new-nonce",
                ["newAccount"] = Base + "new-account",
                ["newOrder"] = Base + "new-order"
            });
        }

        if (request.Method == HttpMethod.Head && url == Base + "new-nonce")
        {
            return WithNonce(new HttpResponseMessage(HttpStatusCode.OK));
        }

        if (request.Method != HttpMethod.Post)
        {
            return Problem(HttpStatusCode.MethodNotAllowed, "malformed", "Beklenmeyen yöntem.");
        }

        if (request.Content!.Headers.ContentType!.ToString() != "application/jose+json")
        {
            return Problem(HttpStatusCode.UnsupportedMediaType, "malformed", "İçerik türü yanlış.");
        }

        var jws = JsonNode.Parse(await request.Content.ReadAsStringAsync(cancellationToken))!.AsObject();
        var header = JsonNode.Parse(FromBase64Url((string)jws["protected"]!))!.AsObject();
        var payloadText = Encoding.UTF8.GetString(FromBase64Url((string)jws["payload"]!));
        var payload = payloadText.Length == 0 ? null : JsonNode.Parse(payloadText)!.AsObject();

        if ((string?)header["alg"] != "ES256" || (string?)header["url"] != url)
        {
            return Problem(HttpStatusCode.BadRequest, "malformed", "alg/url başlığı yanlış.");
        }

        var nonce = (string?)header["nonce"];
        if (nonce == null || !_issuedNonces.Remove(nonce) || RejectNextNonce)
        {
            RejectNextNonce = false;
            return Problem(HttpStatusCode.BadRequest, "badNonce", "Nonce geçersiz.");
        }

        var key = header["jwk"] is JsonObject jwk ? ImportJwk(jwk) : ResolveKid(header);
        if (key == null)
        {
            return Problem(HttpStatusCode.Unauthorized, "accountDoesNotExist", "Hesap yok.");
        }

        var signingInput = Encoding.ASCII.GetBytes((string)jws["protected"]! + "." + (string)jws["payload"]!);
        if (!key.VerifyData(signingInput, FromBase64Url((string)jws["signature"]!), HashAlgorithmName.SHA256))
        {
            return Problem(HttpStatusCode.Forbidden, "unauthorized", "İmza geçersiz.");
        }

        return url[Base.Length..] switch
        {
            "new-account" => NewAccount(key, (JsonObject)header["jwk"]!, payload),
            "new-order" => NewOrder(payload!),
            "authz/1" => Json(HttpStatusCode.OK, Authorization()),
            "chall/1" => RespondToChallenge(),
            "order/1" => Json(HttpStatusCode.OK, Order()),
            "order/1/finalize" => Finalize(payload!),
            "cert/1" => Certificate(request),
            _ => Problem(HttpStatusCode.NotFound, "malformed", "Bilinmeyen kaynak.")
        };
    }

    private HttpResponseMessage NewAccount(ECDsa key, JsonObject jwk, JsonObject? payload)
    {
        if (payload?["termsOfServiceAgreed"]?.GetValue<bool>() != true)
        {
            return Problem(HttpStatusCode.BadRequest, "userActionRequired", "Koşullar kabul edilmedi.");
        }

        AccountCreations++;
        _accountKey = key;

        // RFC 7638: istemcinin hesabından bağımsız, telden gelen JWK ile.
        var canonical = $"{{\"crv\":\"{jwk["crv"]}\",\"kty\":\"{jwk["kty"]}\",\"x\":\"{jwk["x"]}\",\"y\":\"{jwk["y"]}\"}}";
        _accountThumbprint = AcmeClient.Base64Url(SHA256.HashData(Encoding.UTF8.GetBytes(canonical)));

        var response = Json(HttpStatusCode.Created, new JsonObject { ["status"] = "valid" });
        response.Headers.Location = new Uri(Base + "acct/1");
        return response;
    }

    private HttpResponseMessage NewOrder(JsonObject payload)
    {
        var identifier = payload["identifiers"]!.AsArray().Single()!;
        if ((string?)identifier["type"] != "dns" || (string?)identifier["value"] != ExpectedHostName)
        {
            return Problem(HttpStatusCode.BadRequest, "rejectedIdentifier", "Ad reddedildi.");
        }

        _authorizationStatus = AuthorizationAlreadyValid ? "valid" : "pending";
        _orderStatus = AuthorizationAlreadyValid ? "ready" : "pending";

        var response = Json(HttpStatusCode.Created, Order());
        response.Headers.Location = new Uri(Base + "order/1");
        return response;
    }

    private JsonObject Authorization()
    {
        var challenge = new JsonObject
        {
            ["type"] = "dns-01",
            ["url"] = Base + "chall/1",
            ["token"] = "token-1",
            ["status"] = _authorizationStatus
        };
        if (_authorizationError != null)
        {
            challenge["error"] = _authorizationError.DeepClone();
        }

        return new JsonObject
        {
            ["status"] = _authorizationStatus,
            ["identifier"] = new JsonObject { ["type"] = "dns", ["value"] = ExpectedHostName },
            ["challenges"] = new JsonArray(
                new JsonObject { ["type"] = "http-01", ["url"] = Base + "chall/0", ["token"] = "token-0" },
                challenge)
        };
    }

    private HttpResponseMessage RespondToChallenge()
    {
        var expected = "_acme-challenge." + ExpectedHostName + "=" +
                       AcmeClient.Base64Url(SHA256.HashData(Encoding.ASCII.GetBytes("token-1." + _accountThumbprint)));

        if (FailValidation || !_txtRecords.ContainsValue(expected))
        {
            _authorizationStatus = "invalid";
            _authorizationError = new JsonObject
            {
                ["type"] = "urn:ietf:params:acme:error:dns",
                ["detail"] = "TXT kaydı bulunamadı."
            };
        }
        else
        {
            _authorizationStatus = "valid";
            _orderStatus = "ready";
        }

        return Json(HttpStatusCode.OK, new JsonObject { ["status"] = "processing" });
    }

    private JsonObject Order()
    {
        var order = new JsonObject
        {
            ["status"] = _orderStatus,
            ["authorizations"] = new JsonArray(Base + "authz/1"),
            ["finalize"] = Base + "order/1/finalize"
        };
        if (_orderStatus == "valid")
        {
            order["certificate"] = Base + "cert/1";
        }

        return order;
    }

    private HttpResponseMessage Finalize(JsonObject payload)
    {
        if (_orderStatus != "ready")
        {
            return Problem(HttpStatusCode.Forbidden, "orderNotReady", "Sipariş hazır değil.");
        }

        var csr = CertificateRequest.LoadSigningRequest(
            FromBase64Url((string)payload["csr"]!),
            HashAlgorithmName.SHA256,
            CertificateRequestLoadOptions.UnsafeLoadCertificateExtensions);

        _chain = _authority.Issue(csr, DateTimeOffset.UtcNow.AddDays(90));
        _orderStatus = "valid";
        return Json(HttpStatusCode.OK, Order());
    }

    private HttpResponseMessage Certificate(HttpRequestMessage request)
    {
        if (!request.Headers.Accept.Any(x => x.MediaType == "application/pem-certificate-chain"))
        {
            return Problem(HttpStatusCode.NotAcceptable, "malformed", "Accept başlığı eksik.");
        }

        return WithNonce(new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(_chain!, Encoding.ASCII, "application/pem-certificate-chain")
        });
    }

    private ECDsa? ResolveKid(JsonObject header) =>
        (string?)header["kid"] == Base + "acct/1" ? _accountKey : null;

    private static ECDsa ImportJwk(JsonObject jwk) =>
        ECDsa.Create(new ECParameters
        {
            Curve = ECCurve.NamedCurves.nistP256,
            Q = new ECPoint { X = FromBase64Url((string)jwk["x"]!), Y = FromBase64Url((string)jwk["y"]!) }
        });

    private HttpResponseMessage Json(HttpStatusCode status, JsonObject body) =>
        WithNonce(new HttpResponseMessage(status)
        {
            Content = new StringContent(body.ToJsonString(), Encoding.UTF8, "application/json")
        });

    private HttpResponseMessage Problem(HttpStatusCode status, string type, string detail) =>
        WithNonce(new HttpResponseMessage(status)
        {
            Content = new StringContent(
                new JsonObject
                {
                    ["type"] = AcmeProblemException.ErrorPrefix + type,
                    ["detail"] = detail
                }.ToJsonString(),
                Encoding.UTF8,
                "application/problem+json")
        });

    private HttpResponseMessage WithNonce(HttpResponseMessage response)
    {
        var nonce = "nonce-" + ++_nonceCounter;
        _issuedNonces.Add(nonce);
        response.Headers.Add("Replay-Nonce", nonce);
        return response;
    }

    private static byte[] FromBase64Url(string value)
    {
        var s = value.Replace('-', '+').Replace('_', '/');
        return Convert.FromBase64String(s.PadRight(s.Length + (4 - s.Length % 4) % 4, '='));
    }
}
