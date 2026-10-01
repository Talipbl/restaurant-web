using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;
using Restaurant.Devices.Packaging;

namespace Restaurant.BranchBox.UpdateAgent;

public enum UpdateAgentRunResult
{
    Idle,
    AlreadyHandled,
    Expired,
    OutsideWindow,
    Rejected,
    Healthy,
    Deferred,
    RolledBack,
    Failed
}

/// <summary>Agent'ın kendi kaydı (<c>state/update-agent/</c>; kutu yazamaz).</summary>
public sealed record UpdateAgentJournal
{
    public required long Sequence { get; init; }

    public required string TargetVersion { get; init; }

    public required string PackageFileName { get; init; }

    public required UpdateAgentOutcome Outcome { get; init; }

    public string? ErrorCode { get; init; }

    public required DateTime UpdatedAt { get; init; }
}

/// <summary>
/// bkz. REST-331 Faz 3 - kutunun bıraktığı kurulum isteğini işleyen tur.
///
/// <para>
/// <b>İsteğe güvenilmez.</b> İstek kutunun yazabildiği dizindedir. Agent ondan yalnız "hangi
/// dosya, hangi sıra, hangi koşul" bilgisini alır; paketi KENDİ dizinine kopyalar ve özetini,
/// imzasını, sürümünü ve çalışan sürümden yükseltilebilirliğini o kopya üzerinde, kendi güvendiği
/// anahtarlarla yeniden doğrular. Doğrulama ile kurulum arasında kutunun dosyayı değiştirmesi
/// böylece etkisizdir.
/// </para>
///
/// <para>
/// <b>Başlatma koşulu:</b> bakım penceresi açık, ya da sürüm güvenlik açısından zorunlu, ya da
/// son uygulama zamanı geçmiş. Açık kasa kontrolünü updater yapar ve hiçbir koşulda delinmez.
/// Güvenlik bayrağı da istekten okunduğu için ele geçirilmiş bir kutu onu açabilir; en fazla
/// imzalı ve uyumlu bir paketi pencere dışında kurdurur (kasa kontrolü yine geçerlidir).
/// </para>
/// </summary>
public sealed partial class UpdateAgentProcessor
{
    private readonly UpdateAgentOptions _options;
    private readonly IUpdaterRunner _runner;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<UpdateAgentProcessor> _logger;

    public UpdateAgentProcessor(
        UpdateAgentOptions options,
        IUpdaterRunner runner,
        TimeProvider timeProvider,
        ILogger<UpdateAgentProcessor> logger)
    {
        _options = options;
        _runner = runner;
        _timeProvider = timeProvider;
        _logger = logger;
    }

    public async Task<UpdateAgentRunResult> RunOnceAsync(CancellationToken cancellationToken = default)
    {
        var journal = await TryReadAsync<UpdateAgentJournal>(_options.JournalPath, cancellationToken);

        // Kurulum sürerken agent/makine yeniden başladı: updater journal'ı kaldığı fazdan sürdürür.
        // Pencere ve istek süresi BEKLENMEZ — bakım işareti yüzünden şube zaten satış yapamıyor.
        if (journal?.Outcome == UpdateAgentOutcome.Applying)
        {
            _logger.LogWarning("Yarıda kalmış kurulum sürdürülüyor: {Version} (sıra {Sequence}).",
                journal.TargetVersion, journal.Sequence);
            return await ApplyAsync(journal.Sequence, journal.TargetVersion, journal.PackageFileName, cancellationToken);
        }

        var request = await TryReadAsync<UpdateAgentRequest>(_options.RequestPath, cancellationToken);
        if (request == null)
        {
            return UpdateAgentRunResult.Idle;
        }

        if (journal != null && request.Sequence < journal.Sequence)
        {
            return UpdateAgentRunResult.Idle;
        }

        if (journal != null && request.Sequence == journal.Sequence && IsTerminal(journal.Outcome))
        {
            // Aynı teslimat ikinci kez uygulanmaz (kabul kriteri 9). Sonuç dosyası yalnız eksik ya da
            // farklıysa yeniden yazılır; her turda yazmak dakikada bir gereksiz disk yazımı olurdu.
            var status = await TryReadAsync<UpdateAgentStatus>(_options.StatusPath, cancellationToken);
            if (status == null || status.Sequence != journal.Sequence || status.Outcome != journal.Outcome)
            {
                await EnsureStatusAsync(journal, cancellationToken);
            }

            return UpdateAgentRunResult.AlreadyHandled;
        }

        if (request.ContractVersion != UpdateAgentRequest.CurrentVersion || !IsSafeFileName(request.PackageFileName))
        {
            return await RejectAsync(request, UpdateAgentErrorCodes.InvalidRequest, cancellationToken);
        }

        var now = Now;
        if (now > request.ExpiresAt)
        {
            // Kutu hedefini tazeleyemiyor (çevrimdışı): o arada geri çekilmiş olabilecek bir sürüm kurulmaz.
            return UpdateAgentRunResult.Expired;
        }

        if (!MayStart(request, now))
        {
            return UpdateAgentRunResult.OutsideWindow;
        }

        var rejection = await PrepareAsync(request, cancellationToken);
        if (rejection != null)
        {
            return await RejectAsync(request, rejection, cancellationToken);
        }

        return await ApplyAsync(request.Sequence, request.TargetVersion, request.PackageFileName, cancellationToken);
    }

    /// <summary>Başlatma koşulu; açık kasa kontrolü updater'dadır ve her koşulda geçerlidir.</summary>
    public static bool MayStart(UpdateAgentRequest request, DateTime utcNow) =>
        request.IsSecurityRequired
        || request.ApplyDeadline is { } deadline && utcNow >= deadline
        || MaintenanceWindow.IsOpen(utcNow, request.MaintenanceWindowStart, request.MaintenanceWindowEnd, request.TimeZone);

    /// <summary>
    /// Paketi agent dizinine kopyalar ve kopyayı doğrular.
    /// </summary>
    /// <returns>Red kodu; paket kuruluma hazırsa null.</returns>
    private async Task<string?> PrepareAsync(UpdateAgentRequest request, CancellationToken cancellationToken)
    {
        var source = Path.Combine(_options.BoxPackagesDirectory, request.PackageFileName);
        if (!File.Exists(source))
        {
            return UpdateAgentErrorCodes.PackageMissing;
        }

        Directory.CreateDirectory(_options.AgentPackagesDirectory);
        foreach (var stale in Directory.EnumerateFiles(_options.AgentPackagesDirectory))
        {
            File.Delete(stale);
        }

        var copy = Path.Combine(_options.AgentPackagesDirectory, request.PackageFileName);
        File.Copy(source, copy, overwrite: true);

        if (!string.Equals(await ComputeSha256Async(copy, cancellationToken), request.PackageSha256,
                StringComparison.OrdinalIgnoreCase))
        {
            return UpdateAgentErrorCodes.PackageHashMismatch;
        }

        var keyId = TryReadSigningKeyId(copy);
        if (keyId == null)
        {
            return UpdateAgentErrorCodes.SignatureInvalid;
        }

        if (!KeyIdPattern().IsMatch(keyId) || !File.Exists(Path.Combine(_options.SigningKeysPath, keyId + ".pem")))
        {
            return UpdateAgentErrorCodes.SigningKeyMissing;
        }

        VerifiedBranchBoxPackage verified;
        try
        {
            verified = await new BranchBoxPackageVerifier(new DirectorySigningKeyStore(_options.SigningKeysPath))
                .VerifyAsync(copy, cancellationToken);
        }
        catch (Exception exception) when (exception is CryptographicException or InvalidDataException or JsonException)
        {
            _logger.LogWarning("Paket doğrulanamadı: {ExceptionType}", exception.GetType().Name);
            return UpdateAgentErrorCodes.SignatureInvalid;
        }

        if (!string.Equals(verified.Manifest.Version, request.TargetVersion, StringComparison.Ordinal))
        {
            return UpdateAgentErrorCodes.VersionMismatch;
        }

        try
        {
            verified.Manifest.EnsureCanUpgradeFrom(await ReadActiveVersionAsync(cancellationToken));
        }
        catch (Exception exception) when (exception is InvalidOperationException or InvalidDataException)
        {
            return UpdateAgentErrorCodes.Incompatible;
        }

        return null;
    }

    private async Task<UpdateAgentRunResult> ApplyAsync(
        long sequence,
        string targetVersion,
        string packageFileName,
        CancellationToken cancellationToken)
    {
        var copy = Path.Combine(_options.AgentPackagesDirectory, packageFileName);
        if (!File.Exists(copy))
        {
            await RecordAsync(sequence, targetVersion, packageFileName, UpdateAgentOutcome.Failed,
                UpdateAgentErrorCodes.PackageMissing, cancellationToken);
            return UpdateAgentRunResult.Failed;
        }

        // Journal kurulumdan ÖNCE yazılır: süreç yarıda ölürse bir sonraki tur sürdürmeyi bilir.
        await RecordAsync(sequence, targetVersion, packageFileName, UpdateAgentOutcome.Applying, null, cancellationToken);

        var exitCode = await _runner.ApplyAsync(copy, cancellationToken);

        var (outcome, errorCode, result) = exitCode switch
        {
            UpdaterExitCodes.Success => (UpdateAgentOutcome.Healthy, (string?)null, UpdateAgentRunResult.Healthy),
            UpdaterExitCodes.Deferred => (UpdateAgentOutcome.Deferred, null, UpdateAgentRunResult.Deferred),
            UpdaterExitCodes.RolledBack => (UpdateAgentOutcome.RolledBack, UpdateAgentErrorCodes.UpdaterRolledBack,
                UpdateAgentRunResult.RolledBack),
            null => (UpdateAgentOutcome.Failed, UpdateAgentErrorCodes.UpdaterTimeout, UpdateAgentRunResult.Failed),
            _ => (UpdateAgentOutcome.Failed, UpdateAgentErrorCodes.UpdaterFailed, UpdateAgentRunResult.Failed)
        };

        await RecordAsync(sequence, targetVersion, packageFileName, outcome, errorCode, cancellationToken);

        // Kopya yalnız temiz sonuçlarda silinir. Ertelemede sonraki pencere için, güvenli dönüş
        // YAPILAMAYAN hatada (Failed) elle kurtarma için saklanır: updater'ın belgelenmiş kurtarma
        // yolu AYNI paketle aynı apply komutunu yeniden çalıştırmaktır (bkz. runbook §7.2).
        if (outcome is UpdateAgentOutcome.Healthy or UpdateAgentOutcome.RolledBack)
        {
            TryDelete(copy);
        }

        return result;
    }

    private async Task<UpdateAgentRunResult> RejectAsync(
        UpdateAgentRequest request,
        string errorCode,
        CancellationToken cancellationToken)
    {
        _logger.LogWarning("Kurulum isteği reddedildi: {Version} (sıra {Sequence}) — {Code}.",
            request.TargetVersion, request.Sequence, errorCode);
        await RecordAsync(request.Sequence, request.TargetVersion,
            IsSafeFileName(request.PackageFileName) ? request.PackageFileName : "-",
            UpdateAgentOutcome.Rejected, errorCode, cancellationToken);
        TryDelete(Path.Combine(_options.AgentPackagesDirectory, Path.GetFileName(request.PackageFileName)));

        return UpdateAgentRunResult.Rejected;
    }

    /// <summary>Agent journal'ını ve kutunun okuduğu sonuç dosyasını birlikte yazar.</summary>
    private async Task RecordAsync(
        long sequence,
        string targetVersion,
        string packageFileName,
        UpdateAgentOutcome outcome,
        string? errorCode,
        CancellationToken cancellationToken)
    {
        var journal = new UpdateAgentJournal
        {
            Sequence = sequence,
            TargetVersion = targetVersion,
            PackageFileName = packageFileName,
            Outcome = outcome,
            ErrorCode = errorCode,
            UpdatedAt = Now
        };

        await UpdateAgentFiles.WriteAtomicAsync(_options.JournalPath, journal, cancellationToken);
        await EnsureStatusAsync(journal, cancellationToken);
    }

    private Task EnsureStatusAsync(UpdateAgentJournal journal, CancellationToken cancellationToken) =>
        UpdateAgentFiles.WriteAtomicAsync(_options.StatusPath, new UpdateAgentStatus
        {
            Sequence = journal.Sequence,
            TargetVersion = journal.TargetVersion,
            Outcome = journal.Outcome,
            ErrorCode = journal.ErrorCode,
            UpdatedAt = journal.UpdatedAt
        }, cancellationToken);

    private async Task<string?> ReadActiveVersionAsync(CancellationToken cancellationToken)
    {
        if (!File.Exists(_options.ActiveReleasePath))
        {
            return null;
        }

        await using var stream = File.OpenRead(_options.ActiveReleasePath);
        using var document = await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken);
        return document.RootElement.TryGetProperty("version", out var version) ? version.GetString() : null;
    }

    /// <summary>İmza doğrulamasından ÖNCE hangi anahtarın gerektiğini söyler; "anahtar yok" ile "imza bozuk" ayrı kodlardır.</summary>
    private static string? TryReadSigningKeyId(string packagePath)
    {
        try
        {
            using var archive = ZipFile.OpenRead(packagePath);
            var entry = archive.GetEntry("manifest.json");
            if (entry == null)
            {
                return null;
            }

            using var stream = entry.Open();
            using var document = JsonDocument.Parse(stream);
            return document.RootElement.TryGetProperty("signingKeyId", out var keyId) &&
                   keyId.ValueKind == JsonValueKind.String
                ? keyId.GetString()
                : null;
        }
        catch (Exception exception) when (exception is InvalidDataException or JsonException or IOException)
        {
            return null;
        }
    }

    private async Task<T?> TryReadAsync<T>(string path, CancellationToken cancellationToken) where T : class
    {
        try
        {
            return await UpdateAgentFiles.ReadAsync<T>(path, cancellationToken);
        }
        catch (Exception exception) when (exception is JsonException or IOException)
        {
            _logger.LogWarning("{Path} okunamadı: {ExceptionType}", path, exception.GetType().Name);
            return null;
        }
    }

    private static bool IsTerminal(UpdateAgentOutcome outcome) =>
        outcome is UpdateAgentOutcome.Healthy
            or UpdateAgentOutcome.RolledBack
            or UpdateAgentOutcome.Failed
            or UpdateAgentOutcome.Rejected;

    /// <summary>Paket adı yalnız dosya adıdır: dizin ayracı, <c>..</c> ya da sürücü içeremez.</summary>
    private static bool IsSafeFileName(string? name) =>
        !string.IsNullOrWhiteSpace(name) && SafeFileName().IsMatch(name);

    private static async Task<string> ComputeSha256Async(string path, CancellationToken cancellationToken)
    {
        await using var stream = File.OpenRead(path);
        return Convert.ToHexString(await SHA256.HashDataAsync(stream, cancellationToken)).ToLowerInvariant();
    }

    private static void TryDelete(string path)
    {
        try
        {
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
        catch (IOException)
        {
        }
    }

    private DateTime Now => _timeProvider.GetUtcNow().UtcDateTime;

    [GeneratedRegex(@"^[A-Za-z0-9][A-Za-z0-9._-]{0,127}\.zip$")]
    private static partial Regex SafeFileName();

    [GeneratedRegex("^[A-Za-z0-9][A-Za-z0-9._-]{0,63}$")]
    private static partial Regex KeyIdPattern();
}
