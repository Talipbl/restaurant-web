using Microsoft.Extensions.DependencyInjection;
using Restaurant.Sync.Definition;
using Restaurant.Sync.Dtos;
using Restaurant.Sync.Runtime;
using Restaurant.Sync.Services;
using System;
using System.Threading;
using System.Threading.Tasks;

namespace Restaurant.Sync.Tests.Protocol;

/// <summary>
/// Kutunun tanım kanalı istemcisi, aynı host'taki bulut servisine bağlı. İstek bu derlemenin kutu
/// sözleşmesiyle (protokol 1) gider; bulutun aralığı testte ayrıca kurulur.
/// </summary>
public sealed class CloudBridgeDefinitionSyncClient : IDefinitionSyncClient
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly Guid _boxId;
    private readonly string _credential;

    public CloudBridgeDefinitionSyncClient(IServiceScopeFactory scopeFactory, Guid boxId, string credential)
    {
        _scopeFactory = scopeFactory;
        _boxId = boxId;
        _credential = credential;
    }

    /// <summary>Kutunun buluta gönderdiği son protokol sürümü.</summary>
    public int? LastRequestProtocolVersion { get; private set; }

    public Task<DefinitionSyncBatchDto> FetchAsync(
        string? knownHash, string? expectedHash, int batchIndex, CancellationToken cancellationToken = default)
    {
        var request = new DefinitionSyncRequestDto
        {
            BoxId = _boxId,
            Credential = _credential,
            ProtocolVersion = DefinitionSyncConsts.ProtocolVersion,
            KnownHash = knownHash,
            ExpectedHash = expectedHash,
            BatchIndex = batchIndex
        };
        LastRequestProtocolVersion = request.ProtocolVersion;

        return CloudBridge.CallAsync<IDefinitionSyncAppService, DefinitionSyncRequestDto, DefinitionSyncBatchDto>(
            _scopeFactory, request, (cloud, input) => cloud.GetDefinitionsAsync(input));
    }
}
