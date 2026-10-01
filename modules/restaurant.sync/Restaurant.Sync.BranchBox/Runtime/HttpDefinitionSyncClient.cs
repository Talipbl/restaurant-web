using Microsoft.Extensions.Options;
using Restaurant.Devices.Identity;
using Restaurant.Sync.Definition;
using Restaurant.Sync.Dtos;
using System;
using System.Net.Http;
using System.Net.Http.Json;
using System.Threading;
using System.Threading.Tasks;
using Volo.Abp;
using Volo.Abp.DependencyInjection;

namespace Restaurant.Sync.Runtime;

public class HttpDefinitionSyncClient : IDefinitionSyncClient, ITransientDependency
{
    public const string HttpClientName = "DefinitionSync";
    private readonly IHttpClientFactory _factory;
    private readonly DefinitionSyncOptions _options;
    private readonly IBranchBoxIdentityStore _identityStore;

    public HttpDefinitionSyncClient(
        IHttpClientFactory factory,
        IOptions<DefinitionSyncOptions> options,
        IBranchBoxIdentityStore identityStore)
    {
        _factory = factory;
        _options = options.Value;
        _identityStore = identityStore;
    }

    public async Task<DefinitionSyncBatchDto> FetchAsync(
        string? knownHash,
        string? expectedHash,
        int batchIndex,
        CancellationToken cancellationToken = default)
    {
        if (!_options.IsConfigured)
        {
            throw new BusinessException(SyncErrorCodes.DefinitionSyncRejected)
                .WithData("Reason", "DefinitionSync yapılandırılmamış");
        }

        var identity = await _identityStore.ReadAsync(cancellationToken);
        if (identity == null || identity.IsRevoked || string.IsNullOrWhiteSpace(identity.Credential))
        {
            throw new BusinessException(SyncErrorCodes.DefinitionSyncRejected)
                .WithData("Reason", "BranchBox kimliği provizyonlanmamış veya iptal edilmiş");
        }

        var client = _factory.CreateClient(HttpClientName);
        client.Timeout = _options.RequestTimeout;
        var response = await client.PostAsJsonAsync(
            new Uri(new Uri(_options.CloudBaseUrl!.TrimEnd('/') + "/"), "api/sync/definitions"),
            new DefinitionSyncRequestDto
            {
                BoxId = identity.BoxId,
                Credential = identity.Credential,
                ProtocolVersion = DefinitionSyncConsts.ProtocolVersion,
                KnownHash = knownHash,
                ExpectedHash = expectedHash,
                BatchIndex = batchIndex
            }, cancellationToken);

        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync<DefinitionSyncBatchDto>(cancellationToken: cancellationToken)
            ?? throw new BusinessException(SyncErrorCodes.DefinitionSyncRejected)
                .WithData("Reason", "Bulut boş yanıt döndü");
    }
}
