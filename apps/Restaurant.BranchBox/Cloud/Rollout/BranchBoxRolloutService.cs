using System.Security.Cryptography;
using Microsoft.Extensions.Options;
using Restaurant.Devices.Dtos;
using Restaurant.Devices.Identity;
using Restaurant.Devices.Packaging;
using Restaurant.Devices.Rollout;

namespace Restaurant.BranchBox.Cloud.Rollout;

public enum BranchBoxRolloutRunStatus
{
    NotProvisioned,
    Revoked,
    Rejected,

    /// <summary>Kiracıda kanal kapalı ya da hedef yok ya da hedef sonuçlandı: uzun aralıkla yokla.</summary>
    Idle,

    /// <summary>Paket hazır, kurulum agent'ı bekliyor; ya da iş sürüyor: normal aralıkla yokla.</summary>
    Pending,

    Failed
}

/// <summary>
/// bkz. REST-331 Faz 2 - kutunun yazılım hedefini işleyen tur.
///
/// <para>
/// <b>Kutu kurmaz, hazırlar.</b> Kutu servisi LocalService'tir; release, pointer, servis ve
/// veritabanı üzerinde yetkisi yoktur. Bu tur hedefi çeker, paketi indirir, özetini ve İMZASINI
/// doğrular, çalışan sürümden yükseltilebilir olduğunu sınar ve yetkili UpdateAgent'a (Faz 3)
/// bir istek bırakır. Agent imzayı kendisi yeniden doğrular; buradaki doğrulama, bozuk ya da
/// uyumsuz bir paketi bakım penceresine kadar taşımamak içindir.
/// </para>
///
/// <para>
/// <b>Sıra:</b> kutu, elindekinden KÜÇÜK sıralı bir hedefi yok sayar (eski bir cevabın yeniden
/// oynatılması kutuyu geri götüremez); aynı sırayı ikinci kez hazırlamaz (kabul kriteri 9).
/// </para>
/// </summary>
public sealed class BranchBoxRolloutService
{
    private readonly IBranchBoxIdentityStore _identityStore;
    private readonly IBranchBoxRolloutClient _client;
    private readonly IBranchBoxRolloutStateStore _stateStore;
    private readonly BranchBoxPaths _paths;
    private readonly BranchBoxRuntimeInfo _runtimeInfo;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<BranchBoxRolloutService> _logger;

    public BranchBoxRolloutService(
        IBranchBoxIdentityStore identityStore,
        IBranchBoxRolloutClient client,
        IBranchBoxRolloutStateStore stateStore,
        BranchBoxPaths paths,
        BranchBoxRuntimeInfo runtimeInfo,
        TimeProvider timeProvider,
        ILogger<BranchBoxRolloutService> logger)
    {
        _identityStore = identityStore;
        _client = client;
        _stateStore = stateStore;
        _paths = paths;
        _runtimeInfo = runtimeInfo;
        _timeProvider = timeProvider;
        _logger = logger;
    }

    private string PackagesDirectory => Path.Combine(_paths.RolloutDirectory, UpdateAgentFiles.PackagesDirectoryName);

    private string RequestPath => Path.Combine(_paths.RolloutDirectory, UpdateAgentFiles.RequestFileName);

    private string StatusPath => Path.Combine(_paths.RolloutDirectory, UpdateAgentFiles.StatusFileName);

    public async Task<BranchBoxRolloutRunStatus> RunOnceAsync(CancellationToken cancellationToken = default)
    {
        var identity = await _identityStore.ReadAsync(cancellationToken);
        if (identity == null)
        {
            return BranchBoxRolloutRunStatus.NotProvisioned;
        }

        if (identity.IsRevoked)
        {
            return BranchBoxRolloutRunStatus.Revoked;
        }

        var state = await _stateStore.ReadAsync(cancellationToken);
        state.LastPullAttemptAt = Now;

        BranchBoxDesiredStateResponseDto response;
        try
        {
            response = await _client.GetDesiredStateAsync(new BranchBoxDesiredStateRequestDto
            {
                BoxId = identity.BoxId,
                Credential = identity.Credential,
                ProtocolVersion = BranchBoxRolloutConsts.DesiredStateProtocolVersion,
                KnownSequence = state.Sequence
            }, cancellationToken);
        }
        catch (Exception exception) when (exception is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            // Çevrimdışı olmak arıza değildir: elde hazırlanmış istek varsa agent onu süresi
            // dolana kadar değerlendirebilir.
            _logger.LogWarning("Yazılım hedefi çekilemedi: {ExceptionType}", exception.GetType().Name);
            await _stateStore.SaveAsync(state, cancellationToken);
            return BranchBoxRolloutRunStatus.Failed;
        }

        if (!response.Accepted)
        {
            await _stateStore.SaveAsync(state, cancellationToken);
            return response.IsRevoked ? BranchBoxRolloutRunStatus.Revoked : BranchBoxRolloutRunStatus.Rejected;
        }

        state.LastPullSuccessAt = Now;
        state.IsEnabled = response.IsEnabled;

        if (!response.IsEnabled)
        {
            // Kanal kapatıldı (geri alma yolu): hazırlanmış istek geri çekilir, kutu kurulu
            // sürümünde kalır. Sıra korunur — kanal yeniden açıldığında aynı teslimat tekrar
            // hazırlanmaz, yenisi gelir.
            WithdrawRequest();
            state.ClearTarget();
            await _stateStore.SaveAsync(state, cancellationToken);
            return BranchBoxRolloutRunStatus.Idle;
        }

        if (response.Sequence < state.Sequence)
        {
            _logger.LogWarning(
                "Bulut eski sıralı bir yazılım hedefi döndürdü ({Received} < {Known}); yok sayıldı.",
                response.Sequence, state.Sequence);
            await _stateStore.SaveAsync(state, cancellationToken);
            return BranchBoxRolloutRunStatus.Idle;
        }

        ApplyDelivery(state, response);

        if (!state.HasTarget)
        {
            WithdrawRequest();
            DeletePackagesExcept(null);
            await _stateStore.SaveAsync(state, cancellationToken);
            return BranchBoxRolloutRunStatus.Idle;
        }

        var status = await AdvanceAsync(state, identity, cancellationToken);
        await ReportIfChangedAsync(state, identity, cancellationToken);
        await _stateStore.SaveAsync(state, cancellationToken);

        return status;
    }

    /// <summary>
    /// Cevabı yerel duruma işler. Yeni sıra ÖNCEKİ teslimatın isteğini ve paketlerini geçersiz
    /// kılar: agent'ın artık hedef olmayan bir sürümü kurmaması için istek hemen geri çekilir.
    /// </summary>
    private void ApplyDelivery(BranchBoxRolloutLocalState state, BranchBoxDesiredStateResponseDto response)
    {
        var isNewDelivery = response.Sequence != state.Sequence;

        if (isNewDelivery)
        {
            WithdrawRequest();
            state.ClearTarget();
            state.Sequence = response.Sequence;

            if (response.HasTarget)
            {
                state.ReleaseId = response.ReleaseId;
                state.TargetVersion = response.TargetVersion;
                state.PackageSha256 = response.PackageSha256?.ToLowerInvariant();
                state.PackageSizeBytes = response.PackageSizeBytes;
                state.SigningKeyId = response.SigningKeyId;
                state.State = BranchBoxSoftwareUpdateState.Pending;
            }

            DeletePackagesExcept(state.TargetVersion);
        }

        // Teslimattan bağımsız değişebilenler her turda tazelenir: pencere kiracı ayarıdır,
        // geçerlilik süresi her cevapta ileri kayar, güvenlik zorunluluğu sonradan işaretlenebilir
        // (sıra artar, ama güvenlik için tekrar yazmak zararsız).
        state.IsSecurityRequired = response.HasTarget && response.IsSecurityRequired;
        state.ApplyDeadline = response.ApplyDeadline;
        state.MaintenanceWindowStart = response.MaintenanceWindowStart;
        state.MaintenanceWindowEnd = response.MaintenanceWindowEnd;
        state.TimeZone = response.TimeZone;
        state.ExpiresAt = response.ExpiresAt;
    }

    private async Task<BranchBoxRolloutRunStatus> AdvanceAsync(
        BranchBoxRolloutLocalState state,
        BranchBoxIdentity identity,
        CancellationToken cancellationToken)
    {
        // Hedef sürüm zaten çalışıyorsa güncelleme sonuçlanmıştır: agent kurulumu bitirip servisi
        // yeni sürümle başlattı ve sağlık kontrolü geçti (yoksa eski sürüme dönülmüş olurdu).
        if (IsRunning(state.TargetVersion))
        {
            state.State = BranchBoxSoftwareUpdateState.Healthy;
            state.ErrorCode = null;
            WithdrawRequest();
            DeletePackagesExcept(null);
            return BranchBoxRolloutRunStatus.Idle;
        }

        if (await ApplyAgentStatusAsync(state, cancellationToken))
        {
            // Ertelenmiş (açık kasa) isteğin süresi de ileri kaymalı; yoksa bir sonraki pencerede
            // agent onu süresi dolmuş sayar.
            if (!state.IsSettled && state.PreparedSequence == state.Sequence && File.Exists(RequestPath))
            {
                await WriteRequestAsync(state, cancellationToken);
            }

            return state.IsSettled ? BranchBoxRolloutRunStatus.Idle : BranchBoxRolloutRunStatus.Pending;
        }

        if (state.IsSettled)
        {
            return BranchBoxRolloutRunStatus.Idle;
        }

        if (state.PreparedSequence == state.Sequence && File.Exists(RequestPath))
        {
            // Hazırlık bitti; kurulum agent'ın ve bakım penceresinin işi. İstek yine de her
            // başarılı çekişte TAZELENİR: geçerlilik süresi ileri kaymazsa agent, pencere gelmeden
            // süresi dolmuş bir istek görür ve kurulumu hiç başlatmaz.
            await WriteRequestAsync(state, cancellationToken);
            state.State ??= BranchBoxSoftwareUpdateState.Scheduled;
            return BranchBoxRolloutRunStatus.Pending;
        }

        var packagePath = Path.Combine(PackagesDirectory, PackageFileName(state.TargetVersion!));

        if (!File.Exists(packagePath))
        {
            await SetStateAsync(state, identity, BranchBoxSoftwareUpdateState.Downloading, null, cancellationToken);

            var downloaded = await DownloadAsync(state, identity, packagePath, cancellationToken);
            if (downloaded != null)
            {
                state.State = BranchBoxSoftwareUpdateState.Failed;
                state.ErrorCode = downloaded;
                return BranchBoxRolloutRunStatus.Failed;
            }
        }

        await SetStateAsync(state, identity, BranchBoxSoftwareUpdateState.Validating, null, cancellationToken);

        var validationError = await ValidateAsync(state, packagePath, cancellationToken);
        if (validationError != null)
        {
            File.Delete(packagePath);
            state.State = BranchBoxSoftwareUpdateState.Blocked;
            state.ErrorCode = validationError;
            return BranchBoxRolloutRunStatus.Idle;
        }

        await WriteRequestAsync(state, cancellationToken);

        state.PreparedSequence = state.Sequence;
        state.State = BranchBoxSoftwareUpdateState.Scheduled;
        state.ErrorCode = null;
        return BranchBoxRolloutRunStatus.Pending;
    }

    /// <summary>
    /// Paketi kaldığı yerden indirir ve ZIP'in tamamının özetini sınar.
    /// </summary>
    /// <returns>Hata kodu; başarıda null.</returns>
    private async Task<string?> DownloadAsync(
        BranchBoxRolloutLocalState state,
        BranchBoxIdentity identity,
        string packagePath,
        CancellationToken cancellationToken)
    {
        Directory.CreateDirectory(PackagesDirectory);
        var partialPath = packagePath + ".partial";

        try
        {
            await using (var partial = new FileStream(partialPath, FileMode.OpenOrCreate, FileAccess.ReadWrite))
            {
                // Hedef boyuttan uzun parça bozuktur; baştan başlanır.
                if (partial.Length > state.PackageSizeBytes)
                {
                    partial.SetLength(0);
                }

                var offset = partial.Length;
                if (offset < state.PackageSizeBytes || state.PackageSizeBytes == 0)
                {
                    partial.Position = offset;
                    await _client.DownloadPackageAsync(
                        identity.BoxId, identity.Credential, state.ReleaseId!.Value, offset, partial, cancellationToken);
                }
            }
        }
        catch (Exception exception) when (exception is HttpRequestException or IOException or InvalidDataException
                                              or TaskCanceledException && !cancellationToken.IsCancellationRequested)
        {
            if (exception is InvalidDataException)
            {
                File.Delete(partialPath);
            }

            _logger.LogWarning("Güncelleme paketi indirilemedi: {ExceptionType}", exception.GetType().Name);
            return BranchBoxRolloutErrorCodes.DownloadFailed;
        }

        var actual = await ComputeSha256Async(partialPath, cancellationToken);
        if (!string.Equals(actual, state.PackageSha256, StringComparison.OrdinalIgnoreCase))
        {
            File.Delete(partialPath);
            _logger.LogWarning("İndirilen paketin özeti tutmadı; bir sonraki turda baştan indirilecek.");
            return BranchBoxRolloutErrorCodes.PackageHashMismatch;
        }

        File.Move(partialPath, packagePath, overwrite: true);
        return null;
    }

    /// <summary>
    /// Paketi updater'la AYNI doğrulayıcıdan geçirir ve çalışan sürümden yükseltilebilir
    /// olduğunu sınar. Buradaki hatalar kendiliğinden düzelmez (anahtar eksik, imza bozuk,
    /// uyumsuz sürüm): kutu <c>Blocked</c> olur ve yeni bir teslimat bekler.
    /// </summary>
    /// <returns>Hata kodu; başarıda null.</returns>
    private async Task<string?> ValidateAsync(
        BranchBoxRolloutLocalState state,
        string packagePath,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(state.SigningKeyId) ||
            !File.Exists(Path.Combine(_paths.UpdateKeysDirectory, Path.GetFileName(state.SigningKeyId) + ".pem")))
        {
            return BranchBoxRolloutErrorCodes.SigningKeyMissing;
        }

        VerifiedBranchBoxPackage verified;
        try
        {
            var verifier = new BranchBoxPackageVerifier(new DirectorySigningKeyStore(_paths.UpdateKeysDirectory));
            verified = await verifier.VerifyAsync(packagePath, cancellationToken);
        }
        catch (Exception exception) when (exception is CryptographicException or InvalidDataException
                                              or System.Text.Json.JsonException)
        {
            _logger.LogWarning("Güncelleme paketi doğrulanamadı: {ExceptionType}", exception.GetType().Name);
            return BranchBoxRolloutErrorCodes.SignatureInvalid;
        }

        if (!string.Equals(verified.Manifest.Version, state.TargetVersion, StringComparison.Ordinal))
        {
            return BranchBoxRolloutErrorCodes.VersionMismatch;
        }

        try
        {
            verified.Manifest.EnsureCanUpgradeFrom(_runtimeInfo.Version);
        }
        catch (Exception exception) when (exception is InvalidOperationException or InvalidDataException)
        {
            return BranchBoxRolloutErrorCodes.Incompatible;
        }

        return null;
    }

    /// <summary>
    /// Agent'ın (Faz 3) yazdığı sonucu okur. Yalnız GÜNCEL teslimata ait sonuç dikkate alınır.
    /// </summary>
    /// <returns>Güncel teslimata ait bir sonuç işlendiyse true.</returns>
    private async Task<bool> ApplyAgentStatusAsync(BranchBoxRolloutLocalState state, CancellationToken cancellationToken)
    {
        UpdateAgentStatus? status;
        try
        {
            status = await UpdateAgentFiles.ReadAsync<UpdateAgentStatus>(StatusPath, cancellationToken);
        }
        catch (Exception exception) when (exception is IOException or System.Text.Json.JsonException)
        {
            return false;
        }

        if (status == null || status.Sequence != state.Sequence ||
            !string.Equals(status.TargetVersion, state.TargetVersion, StringComparison.Ordinal))
        {
            return false;
        }

        state.State = status.Outcome switch
        {
            UpdateAgentOutcome.Applying => BranchBoxSoftwareUpdateState.Applying,
            UpdateAgentOutcome.Healthy => BranchBoxSoftwareUpdateState.Healthy,
            UpdateAgentOutcome.RolledBack => BranchBoxSoftwareUpdateState.RolledBack,
            UpdateAgentOutcome.Rejected => BranchBoxSoftwareUpdateState.Blocked,

            // Açık kasa: arıza değil, bir sonraki uygun anı bekliyor.
            UpdateAgentOutcome.Deferred => BranchBoxSoftwareUpdateState.Scheduled,
            _ => BranchBoxSoftwareUpdateState.Failed
        };
        state.ErrorCode = status.ErrorCode;
        return true;
    }

    private async Task SetStateAsync(
        BranchBoxRolloutLocalState state,
        BranchBoxIdentity identity,
        BranchBoxSoftwareUpdateState value,
        string? errorCode,
        CancellationToken cancellationToken)
    {
        state.State = value;
        state.ErrorCode = errorCode;
        await ReportIfChangedAsync(state, identity, cancellationToken);
        await _stateStore.SaveAsync(state, cancellationToken);
    }

    /// <summary>
    /// Durumu buluta bildirir; aynı durum aynı teslimat için ikinci kez gönderilmez. Gönderim
    /// başarısızsa bir sonraki turda yeniden denenir (bildirilen durum kaydedilmez).
    /// </summary>
    private async Task ReportIfChangedAsync(
        BranchBoxRolloutLocalState state,
        BranchBoxIdentity identity,
        CancellationToken cancellationToken)
    {
        if (state.State == null || state.Sequence <= 0 ||
            state.ReportedSequence == state.Sequence && state.ReportedState == state.State)
        {
            return;
        }

        try
        {
            var result = await _client.ReportAsync(new BranchBoxSoftwareUpdateReportDto
            {
                BoxId = identity.BoxId,
                Credential = identity.Credential,
                Sequence = state.Sequence,
                State = state.State.Value,
                ErrorCode = state.ErrorCode
            }, cancellationToken);

            if (result.Accepted)
            {
                state.ReportedSequence = state.Sequence;
                state.ReportedState = state.State;
            }
        }
        catch (Exception exception) when (exception is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            _logger.LogWarning("Yazılım güncelleme durumu bildirilemedi: {ExceptionType}", exception.GetType().Name);
        }
    }

    private Task WriteRequestAsync(BranchBoxRolloutLocalState state, CancellationToken cancellationToken) =>
        UpdateAgentFiles.WriteAtomicAsync(RequestPath, new UpdateAgentRequest
        {
            Sequence = state.Sequence,
            TargetVersion = state.TargetVersion!,
            PackageFileName = PackageFileName(state.TargetVersion!),
            PackageSha256 = state.PackageSha256!,
            IsSecurityRequired = state.IsSecurityRequired,
            ApplyDeadline = state.ApplyDeadline,
            MaintenanceWindowStart = state.MaintenanceWindowStart,
            MaintenanceWindowEnd = state.MaintenanceWindowEnd,
            TimeZone = state.TimeZone,
            ExpiresAt = state.ExpiresAt ?? Now,
            CreatedAt = Now
        }, cancellationToken);

    private void WithdrawRequest()
    {
        if (File.Exists(RequestPath))
        {
            File.Delete(RequestPath);
        }
    }

    /// <summary>Hedef dışındaki paketleri siler; disk yalnız güncel hedefin paketini taşır.</summary>
    private void DeletePackagesExcept(string? targetVersion)
    {
        if (!Directory.Exists(PackagesDirectory))
        {
            return;
        }

        var keep = targetVersion == null ? null : PackageFileName(targetVersion);
        foreach (var file in Directory.EnumerateFiles(PackagesDirectory))
        {
            var name = Path.GetFileName(file);
            if (keep != null && (name == keep || name == keep + ".partial"))
            {
                continue;
            }

            File.Delete(file);
        }
    }

    private bool IsRunning(string? targetVersion) =>
        Version.TryParse(targetVersion, out var target) &&
        Version.TryParse(_runtimeInfo.Version, out var running) &&
        target == running;

    /// <summary>Sürüm dosya adına girer; adı yalnız güvenli karakterlerle sınırlıdır.</summary>
    private static string PackageFileName(string version) =>
        "branchbox-" + string.Concat(version.Where(c => char.IsAsciiLetterOrDigit(c) || c is '.' or '-')) + ".zip";

    private static async Task<string> ComputeSha256Async(string path, CancellationToken cancellationToken)
    {
        await using var stream = File.OpenRead(path);
        return Convert.ToHexString(await SHA256.HashDataAsync(stream, cancellationToken)).ToLowerInvariant();
    }

    private DateTime Now => _timeProvider.GetUtcNow().UtcDateTime;
}
