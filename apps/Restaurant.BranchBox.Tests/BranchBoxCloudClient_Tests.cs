using System.Net;
using System.Text;
using Microsoft.Extensions.Options;
using Restaurant.BranchBox.Cloud;
using Restaurant.Devices.Dtos;
using Shouldly;
using Xunit;

namespace Restaurant.BranchBox.Tests;

public sealed class BranchBoxCloudClient_Tests
{
    [Fact]
    public async Task Heartbeat_Should_Post_To_Expected_Endpoint_Without_Secret_In_Url()
    {
        const string credential = "sentinel-credential";
        var handler = new RecordingHandler(
            "{\"accepted\":true,\"isRevoked\":false,\"serverTime\":\"2026-09-05T10:00:00Z\"}");
        var client = new BranchBoxCloudClient(
            new SingleHttpClientFactory(new HttpClient(handler)),
            Options.Create(new BranchBoxCloudAgentOptions
            {
                Enabled = true,
                CloudBaseUrl = "https://tenant.example.test"
            }));

        var result = await client.HeartbeatAsync(new BranchBoxHeartbeatDto
        {
            BoxId = Guid.NewGuid(),
            Credential = credential
        });

        result.Accepted.ShouldBeTrue();
        handler.RequestUri.ShouldBe(new Uri("https://tenant.example.test/api/devices/branch-boxes/heartbeat"));
        handler.RequestUri!.ToString().ShouldNotContain(credential);
        handler.RequestBody.ShouldContain(credential);
    }

    private sealed class SingleHttpClientFactory : IHttpClientFactory
    {
        private readonly HttpClient _client;

        public SingleHttpClientFactory(HttpClient client) => _client = client;

        public HttpClient CreateClient(string name) => _client;
    }

    private sealed class RecordingHandler : HttpMessageHandler
    {
        private readonly string _responseBody;

        public RecordingHandler(string responseBody) => _responseBody = responseBody;

        public Uri? RequestUri { get; private set; }
        public string RequestBody { get; private set; } = string.Empty;

        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            RequestUri = request.RequestUri;
            RequestBody = await request.Content!.ReadAsStringAsync(cancellationToken);
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(_responseBody, Encoding.UTF8, "application/json")
            };
        }
    }
}
