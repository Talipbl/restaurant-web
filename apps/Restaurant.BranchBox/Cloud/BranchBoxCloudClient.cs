using System.Net.Http.Json;
using Microsoft.Extensions.Options;
using Restaurant.Devices.Dtos;

namespace Restaurant.BranchBox.Cloud;

public interface IBranchBoxCloudClient
{
    Task<EnrollBranchBoxResultDto> EnrollAsync(
        EnrollBranchBoxDto request,
        CancellationToken cancellationToken = default);

    Task<BranchBoxHeartbeatResultDto> HeartbeatAsync(
        BranchBoxHeartbeatDto request,
        CancellationToken cancellationToken = default);
}

public sealed class BranchBoxCloudClient : IBranchBoxCloudClient
{
    public const string HttpClientName = "BranchBoxCloud";
    private readonly IHttpClientFactory _httpClientFactory;
    private readonly BranchBoxCloudAgentOptions _options;

    public BranchBoxCloudClient(
        IHttpClientFactory httpClientFactory,
        IOptions<BranchBoxCloudAgentOptions> options)
    {
        _httpClientFactory = httpClientFactory;
        _options = options.Value;
    }

    public Task<EnrollBranchBoxResultDto> EnrollAsync(
        EnrollBranchBoxDto request,
        CancellationToken cancellationToken = default) =>
        PostAsync<EnrollBranchBoxDto, EnrollBranchBoxResultDto>("api/devices/branch-boxes/enroll", request, cancellationToken);

    public Task<BranchBoxHeartbeatResultDto> HeartbeatAsync(
        BranchBoxHeartbeatDto request,
        CancellationToken cancellationToken = default) =>
        PostAsync<BranchBoxHeartbeatDto, BranchBoxHeartbeatResultDto>("api/devices/branch-boxes/heartbeat", request, cancellationToken);

    private async Task<TResponse> PostAsync<TRequest, TResponse>(
        string relativePath,
        TRequest request,
        CancellationToken cancellationToken)
    {
        if (!_options.IsConfigured)
        {
            throw new InvalidOperationException("BranchBox bulut ajanı yapılandırılmamış.");
        }

        var client = _httpClientFactory.CreateClient(HttpClientName);
        client.Timeout = _options.RequestTimeout;
        var baseUri = new Uri(_options.CloudBaseUrl!.TrimEnd('/') + "/");
        using var response = await client.PostAsJsonAsync(new Uri(baseUri, relativePath), request, cancellationToken);
        response.EnsureSuccessStatusCode();

        return await response.Content.ReadFromJsonAsync<TResponse>(cancellationToken: cancellationToken)
            ?? throw new InvalidDataException("Bulut boş yanıt döndürdü.");
    }
}
