using Microsoft.Extensions.DependencyInjection;
using Restaurant.Sync.Configuration;
using Restaurant.Sync.Dtos;
using Restaurant.Sync.Runtime;
using Restaurant.Sync.Services;
using System;
using System.Threading;
using System.Threading.Tasks;

namespace Restaurant.Sync.Tests.Protocol;

/// <summary>
/// Kutunun yapılandırma kanalı istemcisi, aynı host'taki bulut servisine bağlı. İstek bu derlemenin kutu
/// sözleşmesiyle (protokol 1) gider; bulutun aralığı testte ayrıca kurulur.
/// </summary>
public sealed class CloudBridgeConfigurationSyncClient : IConfigurationSyncClient
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly Guid _boxId;
    private readonly string _credential;

    public CloudBridgeConfigurationSyncClient(IServiceScopeFactory scopeFactory, Guid boxId, string credential)
    {
        _scopeFactory = scopeFactory;
        _boxId = boxId;
        _credential = credential;
    }

    /// <summary>Kutunun buluta gönderdiği son protokol sürümü.</summary>
    public int? LastRequestProtocolVersion { get; private set; }

    public Task<ConfigurationSnapshotDto> FetchAsync(string? knownHash, CancellationToken cancellationToken = default)
    {
        var request = new ConfigurationSyncRequestDto
        {
            BoxId = _boxId,
            Credential = _credential,
            ProtocolVersion = ConfigurationSyncConsts.ProtocolVersion,
            KnownHash = knownHash
        };
        LastRequestProtocolVersion = request.ProtocolVersion;

        return CloudBridge.CallAsync<IConfigurationSyncAppService, ConfigurationSyncRequestDto, ConfigurationSnapshotDto>(
            _scopeFactory, request, (cloud, input) => cloud.GetConfigurationAsync(input));
    }
}
