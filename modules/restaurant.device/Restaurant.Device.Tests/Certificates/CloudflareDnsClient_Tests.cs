using Microsoft.Extensions.Options;
using Restaurant.Devices.Certificates;
using Restaurant.Devices.Certificates.Cloudflare;
using Shouldly;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using Xunit;

namespace Restaurant.Devices.Tests.Certificates;

/// <summary>bkz. REST-331 Faz 4 - Cloudflare istemcisi, kayıt tutan sahte bir API'ye karşı.</summary>
public class CloudflareDnsClient_Tests
{
    private const string HostName = "b-0123456789ab.box.test.local";

    private readonly FakeCloudflareApi _api = new();

    [Fact]
    public async Task Should_Create_Unproxied_A_Record_Then_Update_In_Place()
    {
        var client = CreateClient();

        await client.PublishAsync(HostName, IPAddress.Parse("192.168.1.20"), CancellationToken.None);
        await client.PublishAsync(HostName, IPAddress.Parse("192.168.1.30"), CancellationToken.None);

        var record = _api.Records.Values.Single();
        ((string)record["type"]!).ShouldBe("A");
        ((string)record["name"]!).ShouldBe(HostName);
        ((string)record["content"]!).ShouldBe("192.168.1.30");
        // Proxy'li kayıt terminallere Cloudflare'in adresini döndürürdü; LAN adresine ulaşılamazdı.
        record["proxied"]!.GetValue<bool>().ShouldBeFalse();
        _api.Methods.ShouldContain("PUT");
        _api.Authorizations.ShouldAllBe(x => x == "Bearer test-token");
    }

    /// <summary>Aynı ada birden fazla A kaydı terminalleri rastgele adrese gönderirdi; fazlası silinir.</summary>
    [Fact]
    public async Task Should_Remove_Duplicate_A_Records()
    {
        _api.Seed("A", HostName, "10.0.0.1");
        _api.Seed("A", HostName, "10.0.0.2");

        await CreateClient().PublishAsync(HostName, IPAddress.Parse("10.0.0.3"), CancellationToken.None);

        _api.Records.Values.Single()["content"]!.ToString().ShouldBe("10.0.0.3");
    }

    [Fact]
    public async Task Txt_Record_Should_Be_Created_And_Removed_By_Handle()
    {
        var client = CreateClient();

        var handle = await client.SetTxtAsync("_acme-challenge." + HostName, "deger", CancellationToken.None);
        _api.Records[handle]["content"]!.ToString().ShouldBe("deger");

        await client.RemoveTxtAsync(handle, CancellationToken.None);
        _api.Records.ShouldBeEmpty();
    }

    [Fact]
    public async Task Api_Error_Should_Surface_Cloudflare_Message()
    {
        _api.FailWith = (9109, "Invalid access token");

        var error = await Should.ThrowAsync<CloudflareApiException>(() =>
            CreateClient().PublishAsync(HostName, IPAddress.Parse("10.0.0.3"), CancellationToken.None));

        error.Message.ShouldContain("9109");
    }

    [Fact]
    public async Task Missing_Configuration_Should_Report_Not_Configured()
    {
        var client = new CloudflareDnsClient(new AcmeClient_Tests.SingleClientFactory(_api),
            Options.Create(new BranchBoxCloudflareOptions()));

        var error = await Should.ThrowAsync<BranchBoxCertificateIssueException>(() =>
            client.PublishAsync(HostName, IPAddress.Parse("10.0.0.3"), CancellationToken.None));

        error.ErrorCode.ShouldBe(BranchBoxCertificateErrorCodes.IssuerNotConfigured);
        _api.Methods.ShouldBeEmpty();
    }

    private CloudflareDnsClient CreateClient() =>
        new(new AcmeClient_Tests.SingleClientFactory(_api), Options.Create(new BranchBoxCloudflareOptions
        {
            BaseUrl = FakeCloudflareApi.Base,
            ApiToken = "test-token",
            ZoneId = "zone-1"
        }));

    /// <summary>Cloudflare v4 zarfını (<c>success</c>, <c>errors</c>, <c>result</c>) konuşan bellek içi API.</summary>
    private sealed class FakeCloudflareApi : HttpMessageHandler
    {
        public const string Base = "https://cf.test/client/v4/";
        private const string Zone = Base + "zones/zone-1/dns_records";

        private int _counter;

        public Dictionary<string, JsonObject> Records { get; } = new();

        public List<string> Methods { get; } = new();

        public List<string?> Authorizations { get; } = new();

        public (int Code, string Message)? FailWith { get; set; }

        public void Seed(string type, string name, string content) =>
            Records["rec-" + ++_counter] = new JsonObject { ["type"] = type, ["name"] = name, ["content"] = content };

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Methods.Add(request.Method.Method);
            Authorizations.Add(request.Headers.Authorization?.ToString());

            if (FailWith is { } failure)
            {
                return Envelope(HttpStatusCode.Forbidden, false, null,
                    new JsonArray(new JsonObject { ["code"] = failure.Code, ["message"] = failure.Message }));
            }

            var uri = request.RequestUri!;
            var path = uri.GetLeftPart(UriPartial.Path);
            var body = request.Content == null
                ? null
                : JsonNode.Parse(await request.Content.ReadAsStringAsync(cancellationToken))!.AsObject();

            if (request.Method == HttpMethod.Get && path == Zone)
            {
                var query = System.Web.HttpUtility.ParseQueryString(uri.Query);
                var matches = Records
                    .Where(x => (string?)x.Value["type"] == query["type"] && (string?)x.Value["name"] == query["name"])
                    .Select(x => (JsonNode)new JsonObject { ["id"] = x.Key })
                    .ToArray();
                return Envelope(HttpStatusCode.OK, true, new JsonArray(matches));
            }

            if (request.Method == HttpMethod.Post && path == Zone)
            {
                var id = "rec-" + ++_counter;
                Records[id] = body!;
                return Envelope(HttpStatusCode.OK, true, new JsonObject { ["id"] = id });
            }

            var recordId = path[(Zone.Length + 1)..];
            if (request.Method == HttpMethod.Put)
            {
                Records[recordId] = body!;
                return Envelope(HttpStatusCode.OK, true, new JsonObject { ["id"] = recordId });
            }

            if (request.Method == HttpMethod.Delete && Records.Remove(recordId))
            {
                return Envelope(HttpStatusCode.OK, true, new JsonObject { ["id"] = recordId });
            }

            return Envelope(HttpStatusCode.NotFound, false, null,
                new JsonArray(new JsonObject { ["code"] = 81044, ["message"] = "Record does not exist." }));
        }

        private static HttpResponseMessage Envelope(HttpStatusCode status, bool success, JsonNode? result, JsonArray? errors = null) =>
            new(status)
            {
                Content = new StringContent(new JsonObject
                {
                    ["success"] = success,
                    ["errors"] = errors ?? new JsonArray(),
                    ["result"] = result
                }.ToJsonString(), Encoding.UTF8, "application/json")
            };
    }
}
