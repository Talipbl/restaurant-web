using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using Microsoft.Extensions.Options;
using Restaurant.BranchBox.Cloud;
using Restaurant.Devices.Certificates;
using Restaurant.Devices.Dtos;
using Restaurant.Devices.Identity;

namespace Restaurant.BranchBox.Security.Certificates;

public enum BranchBoxLanCertificateRunStatus
{
    NotProvisioned,
    Revoked,
    Rejected,

    /// <summary>Kanal kapalı ya da yapacak iş yok: uzun aralıkla yokla.</summary>
    Idle,

    /// <summary>CSR gönderildi, sertifika bekleniyor: kısa aralıkla yokla.</summary>
    Pending,

    Failed
}

/// <summary>bkz. REST-331 Faz 4 - kutunun sertifika ucuna istemcisi.</summary>
public interface IBranchBoxLanCertificateClient
{
    Task<BranchBoxCertificateExchangeResponseDto> ExchangeAsync(
        BranchBoxCertificateExchangeRequestDto request,
        CancellationToken cancellationToken = default);
}

public sealed class BranchBoxLanCertificateClient : IBranchBoxLanCertificateClient
{
    private readonly IHttpClientFactory _httpClientFactory;
    private readonly BranchBoxCloudAgentOptions _cloudOptions;

    public BranchBoxLanCertificateClient(IHttpClientFactory httpClientFactory, IOptions<BranchBoxCloudAgentOptions> cloudOptions)
    {
        _httpClientFactory = httpClientFactory;
        _cloudOptions = cloudOptions.Value;
    }

    public async Task<BranchBoxCertificateExchangeResponseDto> ExchangeAsync(
        BranchBoxCertificateExchangeRequestDto request,
        CancellationToken cancellationToken = default)
    {
        if (!_cloudOptions.IsConfigured)
        {
            throw new InvalidOperationException("BranchBox bulut ajanı yapılandırılmamış.");
        }

        var client = _httpClientFactory.CreateClient(BranchBoxCloudClient.HttpClientName);
        client.Timeout = _cloudOptions.RequestTimeout;

        using var response = await client.PostAsJsonAsync(
            new Uri(new Uri(_cloudOptions.CloudBaseUrl!.TrimEnd('/') + "/"), "api/devices/branch-boxes/certificate"),
            request,
            cancellationToken);
        response.EnsureSuccessStatusCode();

        return await response.Content.ReadFromJsonAsync<BranchBoxCertificateExchangeResponseDto>(cancellationToken: cancellationToken)
               ?? throw new InvalidDataException("Bulut boş yanıt döndürdü.");
    }
}

/// <summary>
/// bkz. REST-331 Faz 4 - kutunun LAN sertifikasını yenileyen tur.
///
/// <para>
/// <b>Kutu anahtarı üretir, bulut sertifikayı alır.</b> Tur: adı öğren + çalışan sertifikayı ve LAN
/// adresini bildir → yenileme gerekiyorsa (yönetilen sertifika yok, ad değişti ya da bitişe
/// <see cref="BranchBoxLanCertificateOptions.RenewBeforeDays"/> kaldı) yeni anahtar + CSR gönder →
/// bekleyen anahtarın sertifikası geldiğinde doğrula, TLS'te sına ve etkinleştir.
/// </para>
///
/// <para>
/// Etkinleştirmeden önceki üç denetim bağımsızdır ve her biri tek başına reddeder: sertifikanın
/// genel anahtarı bekleyen anahtarla aynı, zincir güvenilir köke bağlanıyor ve adı/süresi tutuyor,
/// çift gerçek bir TLS el sıkışmasında sunulabiliyor. Reddedilen sertifika sunulmaz; kutu elindeki
/// sertifikayla devam eder, hata kanal raporuna düşer.
/// </para>
/// </summary>
public sealed class BranchBoxLanCertificateService
{
    private readonly IBranchBoxIdentityStore _identityStore;
    private readonly IBranchBoxLanCertificateClient _client;
    private readonly BranchBoxLanCertificateStore _store;
    private readonly BranchBoxCertificateProvider _provider;
    private readonly IBranchBoxLanAddressResolver _addressResolver;
    private readonly BranchBoxLanCertificateChainValidator _chainValidator;
    private readonly BranchBoxLanCertificateHandshakeProbe _handshakeProbe;
    private readonly BranchBoxLanCertificateOptions _options;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<BranchBoxLanCertificateService> _logger;

    public BranchBoxLanCertificateService(
        IBranchBoxIdentityStore identityStore,
        IBranchBoxLanCertificateClient client,
        BranchBoxLanCertificateStore store,
        BranchBoxCertificateProvider provider,
        IBranchBoxLanAddressResolver addressResolver,
        BranchBoxLanCertificateChainValidator chainValidator,
        BranchBoxLanCertificateHandshakeProbe handshakeProbe,
        IOptions<BranchBoxLanCertificateOptions> options,
        TimeProvider timeProvider,
        ILogger<BranchBoxLanCertificateService> logger)
    {
        _identityStore = identityStore;
        _client = client;
        _store = store;
        _provider = provider;
        _addressResolver = addressResolver;
        _chainValidator = chainValidator;
        _handshakeProbe = handshakeProbe;
        _options = options.Value;
        _timeProvider = timeProvider;
        _logger = logger;
    }

    private DateTime Now => _timeProvider.GetUtcNow().UtcDateTime;

    public async Task<BranchBoxLanCertificateRunStatus> RunOnceAsync(CancellationToken cancellationToken = default)
    {
        var identity = await _identityStore.ReadAsync(cancellationToken);
        if (identity == null)
        {
            return BranchBoxLanCertificateRunStatus.NotProvisioned;
        }

        if (identity.IsRevoked)
        {
            return BranchBoxLanCertificateRunStatus.Revoked;
        }

        var state = await _store.ReadStateAsync(cancellationToken);
        state.LastAttemptAt = Now;

        var served = _provider.SelectCertificate();
        var lanAddress = _addressResolver.Resolve();

        BranchBoxCertificateExchangeResponseDto response;
        try
        {
            response = await ExchangeAsync(identity, served, lanAddress, csrPem: null, cancellationToken);
        }
        catch (Exception exception) when (exception is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            // Çevrimdışı olmak arıza değildir: kutu elindeki sertifikayla sunmaya devam eder.
            _logger.LogWarning("LAN sertifikası ucu çağrılamadı: {ExceptionType}", exception.GetType().Name);
            await _store.SaveStateAsync(state, cancellationToken);
            return BranchBoxLanCertificateRunStatus.Failed;
        }

        if (!response.Accepted)
        {
            await _store.SaveStateAsync(state, cancellationToken);
            return response.IsRevoked ? BranchBoxLanCertificateRunStatus.Revoked : BranchBoxLanCertificateRunStatus.Rejected;
        }

        state.LastSuccessAt = Now;
        state.IsEnabled = response.IsEnabled;
        if (!response.IsEnabled || string.IsNullOrWhiteSpace(response.HostName))
        {
            // Kanal kapalı (geri alma yolu): etkin sertifika yerinde kalır, yenilenmez.
            await _store.SaveStateAsync(state, cancellationToken);
            return BranchBoxLanCertificateRunStatus.Idle;
        }

        var hostName = response.HostName;
        state.HostName = hostName;

        using var pendingKey = _store.ReadPendingKey();
        var pendingHash = pendingKey != null ? BranchBoxLanCertificateStore.PublicKeySha256(pendingKey) : null;
        if (pendingHash != state.PendingPublicKeySha256)
        {
            // Durum dosyası anahtardan bağımsız bozulmuş olabilir; gerçek olan anahtardır.
            state.PendingPublicKeySha256 = pendingHash;
            state.PendingSubmittedAt = null;
        }

        // 1) Bekleyen anahtarın sertifikası geldi mi?
        if (pendingKey != null &&
            response.RequestPublicKeySha256 == pendingHash &&
            response.CertificateChainPem != null)
        {
            var activated = await TryActivateAsync(state, response.CertificateChainPem, hostName, pendingHash!, cancellationToken);
            if (activated)
            {
                // Yeni parmak izini buluta hemen bildir; kanal gecikmesi bir sonraki tura kalmasın.
                await TryReportAsync(identity, lanAddress, cancellationToken);
            }

            await _store.SaveStateAsync(state, cancellationToken);
            return activated ? BranchBoxLanCertificateRunStatus.Idle : BranchBoxLanCertificateRunStatus.Failed;
        }

        // 2) Yenileme gerekiyor mu?
        if (!NeedsRenewal(hostName))
        {
            if (pendingKey != null)
            {
                // Artık gereksiz (ör. elle kurulmuş sertifika yenilendi); bekleyen anahtar atılır.
                _store.DeletePendingKey();
                state.PendingPublicKeySha256 = null;
                state.PendingSubmittedAt = null;
            }

            state.ErrorCode = response.ErrorCode is BranchBoxCertificateErrorCodes.LanAddressNotPrivate ? response.ErrorCode : null;
            await _store.SaveStateAsync(state, cancellationToken);
            return BranchBoxLanCertificateRunStatus.Idle;
        }

        // 3) Bulutta bekleyen anahtarımız için talep sürüyor mu?
        var isOurRequest = pendingKey != null && response.RequestPublicKeySha256 == pendingHash;
        if (isOurRequest && response.RequestStatus is BranchBoxCertificateRequestStatus.Pending
                or BranchBoxCertificateRequestStatus.Issuing)
        {
            state.ErrorCode = response.ErrorCode;
            await _store.SaveStateAsync(state, cancellationToken);
            return BranchBoxLanCertificateRunStatus.Pending;
        }

        // 4) Talebi (yeniden) gönder. Kalıcı başarısız talep ancak yeni anahtarla açılır ve hız
        //    sınırını yememek için bekletilir.
        var failed = isOurRequest && response.RequestStatus == BranchBoxCertificateRequestStatus.Failed;
        if (failed && state.PendingCreatedAt is { } created && Now - created < _options.FailedRequestRetryDelay)
        {
            state.ErrorCode = response.ErrorCode;
            await _store.SaveStateAsync(state, cancellationToken);
            return BranchBoxLanCertificateRunStatus.Failed;
        }

        return await SubmitAsync(identity, state, hostName, lanAddress, reuseKey: failed ? null : pendingKey, cancellationToken);
    }

    /// <summary>
    /// Yenileme gerekiyor mu: yönetilen sertifika yok (elle kurulmuş sertifika dahil — kanal açılınca
    /// kutu yönetilen ada geçer), adı kutunun adı değil ya da bitişe <c>RenewBeforeDays</c> kaldı.
    /// </summary>
    private bool NeedsRenewal(string hostName)
    {
        if (_store.GetPair(_store.CurrentDirectory) is not { } current)
        {
            return true;
        }

        try
        {
            // CreateFromPemFile(yol) anahtarı da AYNI dosyada arar ve bulamayınca atar; burada
            // yalnız sertifika okunur.
            var (certificate, intermediates) = BranchBoxCertificateInspector.ParseChain(File.ReadAllText(current.CertificatePath));
            using (certificate)
            {
                foreach (var intermediate in intermediates)
                {
                    intermediate.Dispose();
                }

                return !certificate.MatchesHostname(hostName, allowWildcards: false) ||
                       certificate.NotAfter.ToUniversalTime() - Now <= TimeSpan.FromDays(_options.RenewBeforeDays);
            }
        }
        catch (Exception exception) when (exception is CryptographicException or IOException)
        {
            return true;
        }
    }

    private async Task<BranchBoxLanCertificateRunStatus> SubmitAsync(
        BranchBoxIdentity identity,
        BranchBoxLanCertificateLocalState state,
        string hostName,
        string? lanAddress,
        ECDsa? reuseKey,
        CancellationToken cancellationToken)
    {
        ECDsa? created = null;
        var key = reuseKey;
        if (key == null)
        {
            created = _store.CreatePendingKey();
            key = created;
            state.PendingCreatedAt = Now;
        }

        try
        {
            var hash = BranchBoxLanCertificateStore.PublicKeySha256(key);
            state.PendingPublicKeySha256 = hash;

            var response = await ExchangeAsync(identity, _provider.SelectCertificate(), lanAddress, CreateCsr(key, hostName), cancellationToken);
            state.PendingSubmittedAt = Now;
            state.ErrorCode = response.ErrorCode;

            if (!response.Accepted || response.RequestPublicKeySha256 != hash)
            {
                _logger.LogWarning("LAN sertifikası talebi kabul edilmedi: {ErrorCode}", response.ErrorCode);
                await _store.SaveStateAsync(state, cancellationToken);
                return BranchBoxLanCertificateRunStatus.Failed;
            }

            _logger.LogInformation("LAN sertifikası talebi gönderildi ({HostName}).", hostName);
            await _store.SaveStateAsync(state, cancellationToken);
            return BranchBoxLanCertificateRunStatus.Pending;
        }
        catch (Exception exception) when (exception is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            _logger.LogWarning("LAN sertifikası talebi gönderilemedi: {ExceptionType}", exception.GetType().Name);
            await _store.SaveStateAsync(state, cancellationToken);
            return BranchBoxLanCertificateRunStatus.Failed;
        }
        finally
        {
            created?.Dispose();
        }
    }

    private async Task<bool> TryActivateAsync(
        BranchBoxLanCertificateLocalState state,
        string chainPem,
        string hostName,
        string pendingHash,
        CancellationToken cancellationToken)
    {
        string? error;
        X509Certificate2? leaf = null;
        X509Certificate2Collection? intermediates = null;
        try
        {
            (leaf, intermediates) = BranchBoxCertificateInspector.ParseChain(chainPem);
            error = BranchBoxCertificateInspector.PublicKeySha256(leaf) != pendingHash
                ? BranchBoxCertificateErrorCodes.KeyMismatch
                : _chainValidator.Validate(leaf, intermediates, hostName, Now);
        }
        catch (CryptographicException)
        {
            error = BranchBoxCertificateErrorCodes.ChainInvalid;
        }

        try
        {
            if (error == null && !await ProbeAsync(chainPem, cancellationToken))
            {
                error = BranchBoxCertificateErrorCodes.HandshakeFailed;
            }

            if (error != null)
            {
                _logger.LogError("Bulutun verdiği LAN sertifikası etkinleştirilmedi: {ErrorCode}", error);
                state.ErrorCode = error;

                // Aynı anahtar için bulut aynı sertifikayı verecek; anahtar atılır ki sonraki tur yeni
                // bir talep açsın (ör. bozuk ara sertifika düzeltildiyse).
                _store.DeletePendingKey();
                state.PendingPublicKeySha256 = null;
                state.PendingSubmittedAt = null;
                return false;
            }

            _store.Activate(chainPem);
            state.ActiveThumbprint = leaf!.Thumbprint;
            state.ActiveNotAfter = leaf.NotAfter.ToUniversalTime();
            state.ActivatedAt = Now;
            state.PendingPublicKeySha256 = null;
            state.PendingSubmittedAt = null;
            state.PendingCreatedAt = null;
            state.ErrorCode = null;

            _logger.LogInformation(
                "Yönetilen LAN sertifikası etkinleştirildi ({HostName}, bitiş {NotAfter:u}).", hostName, state.ActiveNotAfter);

            // Sağlayıcı bir sonraki el sıkışmada yeni dosyayı yükler; burada hemen yükletmek
            // etkinleştirmenin sunulabilir olduğunu tur içinde kanıtlar.
            _provider.SelectCertificate();
            return true;
        }
        catch (IOException exception)
        {
            _logger.LogError(exception, "Yönetilen LAN sertifikası yazılamadı.");
            state.ErrorCode = BranchBoxCertificateErrorCodes.ActivationFailed;
            return false;
        }
        finally
        {
            leaf?.Dispose();
            if (intermediates != null)
            {
                foreach (var intermediate in intermediates)
                {
                    intermediate.Dispose();
                }
            }
        }
    }

    /// <summary>Bekleyen anahtar + zinciri geçici bir çift olarak yazıp TLS'te sınar.</summary>
    private async Task<bool> ProbeAsync(string chainPem, CancellationToken cancellationToken)
    {
        var probeDirectory = Path.Combine(_store.RootDirectory, "probe");
        Directory.CreateDirectory(probeDirectory);
        try
        {
            using var key = _store.ReadPendingKey()!;
            var certificatePath = Path.Combine(probeDirectory, BranchBoxLanCertificateStore.CertificateFileName);
            var keyPath = Path.Combine(probeDirectory, BranchBoxLanCertificateStore.KeyFileName);
            await File.WriteAllTextAsync(certificatePath, chainPem, cancellationToken);
            await File.WriteAllTextAsync(keyPath, key.ExportPkcs8PrivateKeyPem(), cancellationToken);

            return await _handshakeProbe.CanServeAsync(certificatePath, keyPath, cancellationToken);
        }
        catch (CryptographicException)
        {
            return false;
        }
        finally
        {
            Directory.Delete(probeDirectory, recursive: true);
        }
    }

    private async Task TryReportAsync(BranchBoxIdentity identity, string? lanAddress, CancellationToken cancellationToken)
    {
        try
        {
            await ExchangeAsync(identity, _provider.SelectCertificate(), lanAddress, csrPem: null, cancellationToken);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            _logger.LogDebug("Etkinleştirme bildirimi gönderilemedi: {ExceptionType}", exception.GetType().Name);
        }
    }

    private Task<BranchBoxCertificateExchangeResponseDto> ExchangeAsync(
        BranchBoxIdentity identity,
        X509Certificate2? served,
        string? lanAddress,
        string? csrPem,
        CancellationToken cancellationToken) =>
        _client.ExchangeAsync(new BranchBoxCertificateExchangeRequestDto
        {
            BoxId = identity.BoxId,
            Credential = identity.Credential,
            ProtocolVersion = BranchBoxCertificateConsts.ProtocolVersion,
            LanAddress = lanAddress,
            CurrentThumbprint = served?.Thumbprint,
            CurrentNotAfter = served?.NotAfter.ToUniversalTime(),
            CsrPem = csrPem
        }, cancellationToken);

    private static string CreateCsr(ECDsa key, string hostName)
    {
        var request = new CertificateRequest("CN=" + hostName, key, HashAlgorithmName.SHA256);
        var san = new SubjectAlternativeNameBuilder();
        san.AddDnsName(hostName);
        request.CertificateExtensions.Add(san.Build());
        return request.CreateSigningRequestPem();
    }
}
