using System;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Options;
using Restaurant.Devices.Identity;
using Restaurant.Sync.Bootstrap;
using Restaurant.Sync.Entities;
using Restaurant.Sync.Events;
using Restaurant.Sync.Outbox;
using Shouldly;
using Xunit;

namespace Restaurant.Sync.Tests.Events.Dispatch;

/// <summary>
/// Kalıcı ret yalnız bulutun cevabındaki karardır. Vekil, WAF ya da eski bulutun döndürdüğü HTTP
/// hatası geçicidir: kalıcı sayılırsa akış yeniden denenmeden durur.
/// </summary>
public class HttpSyncEventClient_Tests
{
    [Theory]
    [InlineData(HttpStatusCode.BadRequest)]
    [InlineData(HttpStatusCode.Unauthorized)]
    [InlineData(HttpStatusCode.Forbidden)]
    [InlineData(HttpStatusCode.NotFound)]
    [InlineData(HttpStatusCode.UnprocessableEntity)]
    [InlineData(HttpStatusCode.InternalServerError)]
    public async Task An_http_level_failure_should_be_transient(HttpStatusCode statusCode)
    {
        var result = await SendAsync(new HttpResponseMessage(statusCode));

        result.IsSuccess.ShouldBeFalse();
        result.IsPermanentFailure.ShouldBeFalse();
    }

    [Fact]
    public async Task A_permanent_rejection_in_the_cloud_response_should_be_permanent()
    {
        var result = await SendAsync(new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(
                "{\"accepted\":false,\"isPermanentFailure\":true,\"error\":\"Sync:Event:EnvelopeInvalid\"}",
                Encoding.UTF8, "application/json")
        });

        result.IsPermanentFailure.ShouldBeTrue();
    }

    private static Task<SyncEventSendResult> SendAsync(HttpResponseMessage response)
    {
        var client = new HttpSyncEventClient(
            new SingleHttpClientFactory(new HttpClient(new FixedHandler(response))),
            new FixedIdentityStore(new BranchBoxIdentity { BoxId = Guid.NewGuid(), Credential = "kimlik" }),
            Options.Create(new SyncCommandOptions { CloudBaseUrl = "https://bulut.example.test" }));

        var body = new BootstrapRow();
        var id = Guid.NewGuid();
        body.Values["Id"] = System.Text.Json.JsonSerializer.SerializeToElement(id);
        return client.SendAsync(new SyncEventOutbox(Guid.NewGuid(), null, Guid.NewGuid(), $"{SyncEventTypes.Order}/{id}", 1, 1,
            SyncEventTypes.Order, 1, DateTime.UtcNow, null, null, null, body));
    }

    private sealed class SingleHttpClientFactory(HttpClient client) : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => client;
    }

    private sealed class FixedHandler(HttpResponseMessage response) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(response);
    }

    private sealed class FixedIdentityStore(BranchBoxIdentity identity) : IBranchBoxIdentityStore
    {
        public Task<BranchBoxIdentity?> ReadAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult<BranchBoxIdentity?>(identity);

        public Task SaveAsync(BranchBoxIdentity identity, CancellationToken cancellationToken = default) => Task.CompletedTask;

        public Task MarkRevokedAsync(DateTime revokedAt, CancellationToken cancellationToken = default) => Task.CompletedTask;
    }
}
