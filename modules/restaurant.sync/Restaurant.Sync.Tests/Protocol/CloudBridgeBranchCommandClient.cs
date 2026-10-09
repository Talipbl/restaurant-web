using Microsoft.Extensions.DependencyInjection;
using Restaurant.Sync.BranchCommands;
using Restaurant.Sync.Dtos;
using Restaurant.Sync.Services;
using System;
using System.Threading;
using System.Threading.Tasks;

namespace Restaurant.Sync.Tests.Protocol;

/// <summary>
/// Kutunun merkez komutu istemcisi, aynı host'taki bulut servisine bağlı. Çekme isteği bu derlemenin kutu
/// sözleşmesiyle (protokol 1) gider; bulutun aralığı testte ayrıca kurulur.
/// </summary>
public sealed class CloudBridgeBranchCommandClient : IBranchCommandClient
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly Guid _boxId;
    private readonly string _credential;

    public CloudBridgeBranchCommandClient(IServiceScopeFactory scopeFactory, Guid boxId, string credential)
    {
        _scopeFactory = scopeFactory;
        _boxId = boxId;
        _credential = credential;
    }

    /// <summary>Kutunun buluta gönderdiği son protokol sürümü.</summary>
    public int? LastRequestProtocolVersion { get; private set; }

    public Task<BranchCommandEnvelopeDto> PullAsync(CancellationToken cancellationToken = default)
    {
        var request = new PullBranchCommandDto
        {
            BoxId = _boxId,
            Credential = _credential,
            ProtocolVersion = BranchCommandConsts.ProtocolVersion
        };
        LastRequestProtocolVersion = request.ProtocolVersion;

        return CloudBridge.CallAsync<IBranchCommandAppService, PullBranchCommandDto, BranchCommandEnvelopeDto>(
            _scopeFactory, request, (cloud, input) => cloud.PullAsync(input));
    }

    public async Task ReportAsync(ReportBranchCommandOutcomeDto input, CancellationToken cancellationToken = default)
    {
        input.BoxId = _boxId;
        input.Credential = _credential;

        await CloudBridge.CallAsync<IBranchCommandAppService, ReportBranchCommandOutcomeDto, bool>(
            _scopeFactory, input, async (cloud, report) =>
            {
                await cloud.ReportOutcomeAsync(report);
                return true;
            });
    }
}
