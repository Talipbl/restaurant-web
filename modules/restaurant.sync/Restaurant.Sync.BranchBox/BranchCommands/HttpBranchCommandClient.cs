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

namespace Restaurant.Sync.BranchCommands;

public class HttpBranchCommandClient : IBranchCommandClient, ITransientDependency
{
    public const string HttpClientName = "BranchCommands";
    private readonly IHttpClientFactory _factory;
    private readonly BranchCommandOptions _options;
    private readonly IBranchBoxIdentityStore _identityStore;

    public HttpBranchCommandClient(IHttpClientFactory factory, IOptions<BranchCommandOptions> options,
        IBranchBoxIdentityStore identityStore)
    {
        _factory = factory;
        _options = options.Value;
        _identityStore = identityStore;
    }

    public async Task<BranchCommandEnvelopeDto> PullAsync(CancellationToken cancellationToken = default)
    {
        var identity = await RequireIdentityAsync(cancellationToken);
        var response = await Client().PostAsJsonAsync("api/sync/branch-commands/pull", new PullBranchCommandDto
        {
            BoxId = identity.BoxId,
            Credential = identity.Credential,
            ProtocolVersion = BranchCommandConsts.ProtocolVersion
        }, cancellationToken);
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync<BranchCommandEnvelopeDto>(cancellationToken: cancellationToken)
            ?? throw new BusinessException(SyncErrorCodes.BranchCommandInvalidPayload);
    }

    public async Task ReportAsync(ReportBranchCommandOutcomeDto input, CancellationToken cancellationToken = default)
    {
        var identity = await RequireIdentityAsync(cancellationToken);
        input.BoxId = identity.BoxId;
        input.Credential = identity.Credential;
        var response = await Client().PostAsJsonAsync("api/sync/branch-commands/outcomes", input, cancellationToken);
        response.EnsureSuccessStatusCode();
    }

    private HttpClient Client()
    {
        var client = _factory.CreateClient(HttpClientName);
        client.BaseAddress = new Uri(_options.CloudBaseUrl!, UriKind.Absolute);
        client.Timeout = _options.RequestTimeout;
        return client;
    }

    private async Task<BranchBoxIdentity> RequireIdentityAsync(CancellationToken cancellationToken)
    {
        var identity = await _identityStore.ReadAsync(cancellationToken);
        if (identity == null || identity.IsRevoked || string.IsNullOrWhiteSpace(identity.Credential))
            throw new BusinessException(SyncErrorCodes.BranchCommandTargetUnavailable);
        return identity;
    }
}
