using Microsoft.Extensions.Options;
using Restaurant.Devices.Identity;
using Restaurant.Sync.Dtos;
using Restaurant.Sync.Entities;
using System;
using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Threading;
using System.Threading.Tasks;
using Volo.Abp.DependencyInjection;

namespace Restaurant.Sync.Outbox;

public class HttpSyncCommandClient : ISyncCommandClient, ITransientDependency
{
    public const string HttpClientName = "SyncCommand";

    private readonly IHttpClientFactory _httpClientFactory;
    private readonly IBranchBoxIdentityStore _identityStore;
    private readonly SyncCommandOptions _options;

    public HttpSyncCommandClient(
        IHttpClientFactory httpClientFactory,
        IBranchBoxIdentityStore identityStore,
        IOptions<SyncCommandOptions> options)
    {
        _httpClientFactory = httpClientFactory;
        _identityStore = identityStore;
        _options = options.Value;
    }

    public async Task<SyncCommandSendResult> SendAsync(
        SyncCommand command,
        CancellationToken cancellationToken = default)
    {
        if (!_options.IsConfigured)
        {
            return SyncCommandSendResult.TransientFailure("Komut senkronu yapılandırılmamış");
        }

        var identity = await _identityStore.ReadAsync(cancellationToken);
        if (identity == null || string.IsNullOrWhiteSpace(identity.Credential))
        {
            // İlk provizyon veya credential yenilemesi daha sonra tamamlanabilir; bu durumda
            // kuyruğu kalıcı olarak kilitlemek yerine aynı sıra numarası yeniden denenir.
            return SyncCommandSendResult.TransientFailure("BranchBox kimliği henüz provizyonlanmamış");
        }

        if (identity.IsRevoked)
        {
            return SyncCommandSendResult.PermanentFailure("BranchBox kimliği iptal edilmiş");
        }

        var request = new SubmitSyncCommandDto
        {
            CommandId = command.Id,
            PayloadHash = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(
                System.Text.Encoding.UTF8.GetBytes(command.PayloadJson))),
            BoxId = identity.BoxId,
            Credential = identity.Credential,
            TenantId = command.TenantId,
            OrganizationUnitId = command.OrganizationUnitId,
            Seq = command.Seq,
            AggregateType = command.AggregateType,
            AggregateId = command.AggregateId,
            CommandName = command.CommandName,
            PayloadVersion = command.PayloadVersion,
            PayloadJson = command.PayloadJson,
            OccurredAt = command.OccurredAt,
            CatalogVersion = command.CatalogVersion,
            ActorUserId = command.ActorUserId,
            TerminalId = command.TerminalId,
            CausationCommandId = command.CausationCommandId
        };

        var client = _httpClientFactory.CreateClient(HttpClientName);
        client.BaseAddress = new Uri(_options.CloudBaseUrl!, UriKind.Absolute);
        client.Timeout = _options.RequestTimeout;

        using var response = await client.PostAsJsonAsync(
            "api/sync/commands",
            request,
            cancellationToken);

        if (!response.IsSuccessStatusCode)
        {
            var error = $"Bulut komutu HTTP {(int)response.StatusCode} ile reddetti";
            return IsPermanent(response.StatusCode)
                ? SyncCommandSendResult.PermanentFailure(error)
                : SyncCommandSendResult.TransientFailure(error);
        }

        var result = await response.Content.ReadFromJsonAsync<SubmitSyncCommandResultDto>(
            cancellationToken: cancellationToken);
        if (result == null)
        {
            return SyncCommandSendResult.TransientFailure("Bulut boş komut cevabı döndürdü");
        }

        if (result.Accepted || result.IsDuplicate)
        {
            return SyncCommandSendResult.Success();
        }

        return result.IsPermanentFailure
            ? SyncCommandSendResult.PermanentFailure(result.Error)
            : SyncCommandSendResult.TransientFailure(result.Error);
    }

    private static bool IsPermanent(HttpStatusCode statusCode) => statusCode is
        HttpStatusCode.BadRequest or
        HttpStatusCode.Unauthorized or
        HttpStatusCode.Forbidden or
        HttpStatusCode.NotFound or
        HttpStatusCode.Conflict or
        HttpStatusCode.UnprocessableEntity;
}
