using System;
using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Options;
using Restaurant.Devices.Identity;
using Restaurant.Sync.Dtos;
using Restaurant.Sync.Entities;
using Restaurant.Sync.Outbox;
using Volo.Abp.DependencyInjection;

namespace Restaurant.Sync.Events;

/// <summary>
/// Olayı buluta gönderir. Bulut adresi, kutu kimliği ve zaman aşımı komut yoluyla ortaktır: aynı
/// bulut, aynı kimlik.
/// </summary>
public class HttpSyncEventClient : ISyncEventClient, ITransientDependency
{
    public const string HttpClientName = "SyncEvent";

    private readonly IHttpClientFactory _httpClientFactory;
    private readonly IBranchBoxIdentityStore _identityStore;
    private readonly SyncCommandOptions _options;

    public HttpSyncEventClient(
        IHttpClientFactory httpClientFactory,
        IBranchBoxIdentityStore identityStore,
        IOptions<SyncCommandOptions> options)
    {
        _httpClientFactory = httpClientFactory;
        _identityStore = identityStore;
        _options = options.Value;
    }

    public async Task<SyncEventSendResult> SendAsync(SyncEventOutbox @event, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(_options.CloudBaseUrl))
        {
            return SyncEventSendResult.TransientFailure("Bulut adresi yapılandırılmamış");
        }

        var identity = await _identityStore.ReadAsync(cancellationToken);
        if (identity == null || string.IsNullOrWhiteSpace(identity.Credential))
        {
            return SyncEventSendResult.TransientFailure("BranchBox kimliği henüz provizyonlanmamış");
        }

        if (identity.IsRevoked)
        {
            return SyncEventSendResult.PermanentFailure("BranchBox kimliği iptal edilmiş");
        }

        var request = ToRequest(@event.ToEvent(identity.BoxId), identity.Credential);

        var client = _httpClientFactory.CreateClient(HttpClientName);
        client.BaseAddress = new Uri(_options.CloudBaseUrl, UriKind.Absolute);
        client.Timeout = _options.RequestTimeout;

        using var response = await client.PostAsJsonAsync("api/sync/events", request, cancellationToken);

        if (!response.IsSuccessStatusCode)
        {
            var error = $"Bulut olayı HTTP {(int)response.StatusCode} ile reddetti";
            return IsPermanent(response.StatusCode)
                ? SyncEventSendResult.PermanentFailure(error)
                : SyncEventSendResult.TransientFailure(error);
        }

        var result = await response.Content.ReadFromJsonAsync<SubmitSyncEventResultDto>(cancellationToken: cancellationToken);
        if (result == null)
        {
            return SyncEventSendResult.TransientFailure("Bulut boş olay cevabı döndürdü");
        }

        if (result.Accepted || result.IsDuplicate)
        {
            return SyncEventSendResult.Success();
        }

        return result.IsPermanentFailure
            ? SyncEventSendResult.PermanentFailure(result.Error)
            : SyncEventSendResult.TransientFailure(result.Error);
    }

    public static SubmitSyncEventDto ToRequest(SyncEvent @event, string credential)
    {
        var envelope = @event.Envelope;
        return new SubmitSyncEventDto
        {
            EventId = envelope.EventId,
            StreamId = envelope.StreamId,
            StreamSeq = envelope.StreamSeq,
            EventType = envelope.EventType,
            SchemaVersion = envelope.SchemaVersion,
            OccurredAt = envelope.OccurredAt,
            BoxId = envelope.BoxId,
            TenantId = envelope.TenantId,
            OrganizationUnitId = envelope.OrganizationUnitId,
            ActorUserId = envelope.ActorUserId,
            TerminalId = envelope.TerminalId,
            CausationId = envelope.CausationId,
            PayloadHash = envelope.PayloadHash,
            Credential = credential,
            Body = JsonSerializer.SerializeToElement(@event.Body, Bootstrap.BootstrapJson.Options)
        };
    }

    // 404 kalıcı sayılmaz: olay ucu olmayan eski bulut güncellenince olay kabul edilir. Önce bulut
    // güncellenir, sonra kutular.
    private static bool IsPermanent(HttpStatusCode statusCode) => statusCode is
        HttpStatusCode.BadRequest or
        HttpStatusCode.Unauthorized or
        HttpStatusCode.Forbidden or
        HttpStatusCode.UnprocessableEntity;
}
