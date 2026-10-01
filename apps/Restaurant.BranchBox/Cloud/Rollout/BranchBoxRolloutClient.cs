using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.Extensions.Options;
using Restaurant.Devices.Dtos;
using Restaurant.Devices.Rollout;

namespace Restaurant.BranchBox.Cloud.Rollout;

/// <summary>bkz. REST-331 Faz 2 - kutunun rollout uçlarına istemcisi.</summary>
public interface IBranchBoxRolloutClient
{
    Task<BranchBoxDesiredStateResponseDto> GetDesiredStateAsync(
        BranchBoxDesiredStateRequestDto request,
        CancellationToken cancellationToken = default);

    Task<BranchBoxSoftwareUpdateReportResultDto> ReportAsync(
        BranchBoxSoftwareUpdateReportDto request,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Paketi <paramref name="destination"/>'a (aranabilir, konumu <paramref name="offset"/>'te)
    /// yazar; <paramref name="offset"/> sıfırdan büyükse kalan kısmı aralık isteğiyle ister.
    /// Sunucu aralığı karşılamazsa hedef baştan yazılır.
    /// </summary>
    /// <returns>Sunucu aralık isteğini karşıladıysa true; tüm dosyayı gönderdiyse false.</returns>
    Task<bool> DownloadPackageAsync(
        Guid boxId,
        string credential,
        Guid releaseId,
        long offset,
        Stream destination,
        CancellationToken cancellationToken = default);
}

public sealed class BranchBoxRolloutClient : IBranchBoxRolloutClient
{
    private readonly IHttpClientFactory _httpClientFactory;
    private readonly BranchBoxCloudAgentOptions _cloudOptions;
    private readonly BranchBoxRolloutOptions _options;

    public BranchBoxRolloutClient(
        IHttpClientFactory httpClientFactory,
        IOptions<BranchBoxCloudAgentOptions> cloudOptions,
        IOptions<BranchBoxRolloutOptions> options)
    {
        _httpClientFactory = httpClientFactory;
        _cloudOptions = cloudOptions.Value;
        _options = options.Value;
    }

    public Task<BranchBoxDesiredStateResponseDto> GetDesiredStateAsync(
        BranchBoxDesiredStateRequestDto request,
        CancellationToken cancellationToken = default) =>
        PostAsync<BranchBoxDesiredStateRequestDto, BranchBoxDesiredStateResponseDto>(
            "api/devices/branch-boxes/desired-state", request, cancellationToken);

    public Task<BranchBoxSoftwareUpdateReportResultDto> ReportAsync(
        BranchBoxSoftwareUpdateReportDto request,
        CancellationToken cancellationToken = default) =>
        PostAsync<BranchBoxSoftwareUpdateReportDto, BranchBoxSoftwareUpdateReportResultDto>(
            "api/devices/branch-boxes/desired-state/report", request, cancellationToken);

    public async Task<bool> DownloadPackageAsync(
        Guid boxId,
        string credential,
        Guid releaseId,
        long offset,
        Stream destination,
        CancellationToken cancellationToken = default)
    {
        var client = CreateClient(_options.DownloadTimeout);
        using var request = new HttpRequestMessage(
            HttpMethod.Get,
            new Uri(BaseUri(), $"api/devices/branch-boxes/{boxId}/releases/{releaseId}/package"));

        // Sır başlıkta: URL'ye konsaydı vekil ve erişim günlüklerine düşerdi.
        request.Headers.Add(BranchBoxRolloutConsts.CredentialHeaderName, credential);
        if (offset > 0)
        {
            request.Headers.Range = new RangeHeaderValue(offset, null);
        }

        using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);

        if (response.StatusCode == HttpStatusCode.RequestedRangeNotSatisfiable)
        {
            // Yerel parça sunucudaki dosyadan uzun: çağıran baştan başlamalı.
            throw new InvalidDataException("İndirme aralığı sunucudaki paketle uyuşmuyor.");
        }

        response.EnsureSuccessStatusCode();

        var isPartial = response.StatusCode == HttpStatusCode.PartialContent;
        if (offset > 0 && !isPartial)
        {
            // Sunucu aralığı karşılamadı ve dosyanın TAMAMINI gönderiyor: eldeki parçanın arkasına
            // eklemek bozuk paket üretirdi, baştan yazılır.
            destination.SetLength(0);
            destination.Position = 0;
        }

        await using var content = await response.Content.ReadAsStreamAsync(cancellationToken);
        await content.CopyToAsync(destination, cancellationToken);

        return isPartial;
    }

    private async Task<TResponse> PostAsync<TRequest, TResponse>(
        string relativePath,
        TRequest request,
        CancellationToken cancellationToken)
    {
        var client = CreateClient(_cloudOptions.RequestTimeout);
        using var response = await client.PostAsJsonAsync(new Uri(BaseUri(), relativePath), request, cancellationToken);
        response.EnsureSuccessStatusCode();

        return await response.Content.ReadFromJsonAsync<TResponse>(cancellationToken: cancellationToken)
            ?? throw new InvalidDataException("Bulut boş yanıt döndürdü.");
    }

    private HttpClient CreateClient(TimeSpan timeout)
    {
        if (!_cloudOptions.IsConfigured)
        {
            throw new InvalidOperationException("BranchBox bulut ajanı yapılandırılmamış.");
        }

        var client = _httpClientFactory.CreateClient(BranchBoxCloudClient.HttpClientName);
        client.Timeout = timeout;
        return client;
    }

    private Uri BaseUri() => new(_cloudOptions.CloudBaseUrl!.TrimEnd('/') + "/");
}
