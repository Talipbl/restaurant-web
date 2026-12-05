using Microsoft.Extensions.DependencyInjection;
using Restaurant.Sync.Dtos;
using Restaurant.Sync.Runtime;
using Restaurant.Sync.Services;
using System;
using System.Threading;
using System.Threading.Tasks;

namespace Restaurant.Sync.Tests.Protocol;

/// <summary>Kutunun katalog kanalı istemcisi, aynı host'taki bulut servisine bağlı.</summary>
public sealed class CloudBridgeCatalogSyncClient : ICatalogSyncClient
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly Guid _boxId;
    private readonly string _credential;

    public CloudBridgeCatalogSyncClient(IServiceScopeFactory scopeFactory, Guid boxId, string credential)
    {
        _scopeFactory = scopeFactory;
        _boxId = boxId;
        _credential = credential;
    }

    public Task<CatalogSnapshotDto> FetchAsync(DateTime? since, CancellationToken cancellationToken = default) =>
        FetchAsync(since, null, null, cancellationToken);

    public Task<CatalogSnapshotDto> FetchAsync(DateTime? since, Guid? feedGeneration, long? afterSequence,
        CancellationToken cancellationToken = default)
    {
        var request = new CatalogSyncRequestDto
        {
            BoxId = _boxId,
            Credential = _credential,
            Since = since,
            FeedGeneration = feedGeneration,
            AfterSequence = afterSequence
        };

        return CloudBridge.CallAsync<ICatalogSyncAppService, CatalogSyncRequestDto, CatalogSnapshotDto>(
            _scopeFactory, request, (cloud, input) => cloud.GetCatalogAsync(input));
    }
}
