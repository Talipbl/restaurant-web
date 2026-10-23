using System.Net;
using Microsoft.Extensions.Options;
using Restaurant.Devices.ChannelHealth;
using Restaurant.Devices.Dtos;
using Restaurant.Devices.Enums;
using Restaurant.Devices.Identity;
using Restaurant.Sync.Outbox;

namespace Restaurant.BranchBox.Cloud;

public sealed class BranchBoxCloudAgent
{
    private readonly IBranchBoxCloudClient _client;
    private readonly IBranchBoxIdentityStore _identityStore;
    private readonly IBranchBoxHeartbeatCollector _collector;
    private readonly BranchBoxRuntimeInfo _runtimeInfo;
    private readonly BranchBoxOptions _boxOptions;
    private readonly BranchBoxPaths _paths;
    private readonly TimeProvider _timeProvider;
    private readonly IBranchBoxClock _clock;
    private string? _lastCloudError;

    public BranchBoxCloudAgent(
        IBranchBoxCloudClient client,
        IBranchBoxIdentityStore identityStore,
        IBranchBoxHeartbeatCollector collector,
        BranchBoxRuntimeInfo runtimeInfo,
        IOptions<BranchBoxOptions> boxOptions,
        BranchBoxPaths paths,
        TimeProvider timeProvider,
        IBranchBoxClock clock)
    {
        _client = client;
        _identityStore = identityStore;
        _collector = collector;
        _runtimeInfo = runtimeInfo;
        _boxOptions = boxOptions.Value;
        _paths = paths;
        _timeProvider = timeProvider;
        _clock = clock;
    }

    public async Task<BranchBoxCloudRunResult> RunOnceAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            var identity = await _identityStore.ReadAsync(cancellationToken);
            if (identity == null)
            {
                identity = await EnrollAsync(cancellationToken);
                if (identity == null)
                {
                    return File.Exists(_paths.ReprovisionRequiredPath)
                        ? BranchBoxCloudRunResult.ReprovisionRequired()
                        : BranchBoxCloudRunResult.NotProvisioned();
                }
            }
            else
            {
                TryDeleteEnrollmentToken();
            }

            if (identity.IsRevoked)
            {
                return BranchBoxCloudRunResult.Revoked();
            }

            var telemetry = await _collector.CollectAsync(
                _lastCloudError,
                identity.Credential,
                cancellationToken);
            var heartbeatStartedAt = _timeProvider.GetTimestamp();
            // Sözleşme sürümü 2: kanal raporlarının yanında düz alanlar da gönderilir, çünkü kanal
            // raporunu okumayan bulut (sözleşme sürümü 1) yalnız onları okur. Gövde bulutun sert
            // sınırına kutu tarafında sığdırılır.
            var result = await _client.HeartbeatAsync(BranchBoxHeartbeatPayloadGuard.Fit(new BranchBoxHeartbeatDto
            {
                ProtocolVersion = BranchBoxChannelHealthConsts.HeartbeatProtocolVersion,
                Channels = telemetry.Channels.ToList(),
                BoxId = identity.BoxId,
                Credential = identity.Credential,
                Version = _runtimeInfo.Version,
                OperatingSystem = Truncate(_runtimeInfo.OperatingSystem, 128),
                QueueDepth = telemetry.QueueDepth,
                TerminalCount = telemetry.TerminalCount,
                CatalogVersion = telemetry.CatalogVersion,
                CatalogLastSuccessAt = telemetry.CatalogLastSuccessAt,
                CatalogLastAttemptAt = telemetry.CatalogLastAttemptAt,
                CatalogAgeSeconds = telemetry.CatalogAgeSeconds,
                IsCatalogStale = telemetry.IsCatalogStale,
                CatalogConsecutiveFailureCount = telemetry.CatalogConsecutiveFailureCount,
                PendingSyncCommandCount = telemetry.PendingSyncCommandCount,
                OldestPendingSyncCommandAgeSeconds = telemetry.OldestPendingSyncCommandAgeSeconds,
                DeadLetteredSyncCommandCount = telemetry.DeadLetteredSyncCommandCount,
                LastCommandSyncSuccessAt = telemetry.LastCommandSyncSuccessAt,
                BoxTime = telemetry.BoxTime,
                ClockStatus = telemetry.ClockStatus,
                ClockLastSynchronizedAt = telemetry.ClockLastSynchronizedAt,
                ClockDriftMilliseconds = telemetry.ClockDriftMilliseconds,
                ClockRoundTripMilliseconds = telemetry.ClockRoundTripMilliseconds,
                ClockBackwardJumpCount = telemetry.ClockBackwardJumpCount,
                ClockLastBackwardJumpAt = telemetry.ClockLastBackwardJumpAt,
                TerminalClockWarningCount = telemetry.TerminalClockWarningCount,
                Bootstrap = telemetry.Bootstrap,
                LanAddresses = telemetry.LanAddresses?.ToList(),
                LanPort = telemetry.LanPort,
                LastErrorSummary = telemetry.LastErrorSummary
            }), cancellationToken);
            var roundTrip = _timeProvider.GetElapsedTime(heartbeatStartedAt, _timeProvider.GetTimestamp());

            if (result.IsRevoked)
            {
                await _identityStore.MarkRevokedAsync(
                    _timeProvider.GetUtcNow().UtcDateTime,
                    cancellationToken);
                _lastCloudError = null;
                return BranchBoxCloudRunResult.Revoked();
            }

            if (!result.Accepted)
            {
                _lastCloudError = "Bulut BranchBox kimliğini kabul etmedi";
                return BranchBoxCloudRunResult.Rejected();
            }

            _clock.Synchronize(result.ServerTime, roundTrip);
            await SyncActivationStateAsync(identity, result.Status, cancellationToken);
            _lastCloudError = null;
            return BranchBoxCloudRunResult.Success();
        }
        catch (BranchBoxIdentityException exception)
        {
            _lastCloudError = exception.Message;
            return BranchBoxCloudRunResult.ReprovisionRequired();
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            _lastCloudError = "Bulut isteği zaman aşımına uğradı";
            return BranchBoxCloudRunResult.TransientFailure(_lastCloudError);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            _lastCloudError = SafeError(exception);
            return BranchBoxCloudRunResult.TransientFailure(_lastCloudError);
        }
    }

    /// <summary>
    /// Aktivasyon bulutta yapılır, kutu onu heartbeat'ten öğrenir ve kalıcı
    /// kimlik dosyasına yazar.
    ///
    /// <para>
    /// Dosyaya yazmak şart: bayrak yalnız bellekte tutulsaydı kutu her yeniden başlatmada
    /// kendini "aktarım bekliyor" sayar ve bir sonraki heartbeat'e kadar satış kapalı kalırdı.
    /// Ters yön de korunuyor — bulut kutuyu geri alırsa (ör. yeniden aktarım) bayrak geri gelir.
    /// </para>
    /// </summary>
    private async Task SyncActivationStateAsync(
        BranchBoxIdentity identity,
        BranchBoxStatus status,
        CancellationToken cancellationToken)
    {
        // Eski bulut sürümü bu alanı doldurmaz (varsayılan Pending); o durumda kutunun elindeki
        // bayrağa dokunulmaz, aksi hâlde aktif bir kutu sessizce satışa kapanırdı.
        if (status == default)
        {
            return;
        }

        var activationPending = status != BranchBoxStatus.Active;

        if (activationPending == identity.ActivationPending)
        {
            return;
        }

        await _identityStore.SaveAsync(
            new BranchBoxIdentity
            {
                BoxId = identity.BoxId,
                TenantId = identity.TenantId,
                OrganizationUnitId = identity.OrganizationUnitId,
                Credential = identity.Credential,
                ProvisionedAt = identity.ProvisionedAt,
                RevokedAt = identity.RevokedAt,
                ActivationPending = activationPending
            },
            cancellationToken);
    }

    private async Task<BranchBoxIdentity?> EnrollAsync(CancellationToken cancellationToken)
    {
        if (File.Exists(_paths.ReprovisionRequiredPath) || !File.Exists(_paths.EnrollmentTokenPath))
        {
            return null;
        }

        if (!Guid.TryParse(_boxOptions.BoxId, out var boxId) || boxId == Guid.Empty)
        {
            await MarkReprovisionRequiredAsync("BoxId yapılandırması geçersiz.", cancellationToken);
            return null;
        }

        var token = (await File.ReadAllTextAsync(_paths.EnrollmentTokenPath, cancellationToken)).Trim();
        if (string.IsNullOrWhiteSpace(token))
        {
            await MarkReprovisionRequiredAsync("Enrollment token dosyası boş.", cancellationToken);
            return null;
        }

        EnrollBranchBoxResultDto result;
        try
        {
            result = await _client.EnrollAsync(new EnrollBranchBoxDto
            {
                BoxId = boxId,
                EnrollmentToken = token
            }, cancellationToken);
        }
        catch (HttpRequestException exception) when (exception.StatusCode is >= HttpStatusCode.BadRequest and < HttpStatusCode.InternalServerError)
        {
            await MarkReprovisionRequiredAsync(
                "Enrollment reddedildi; yeni tek kullanımlık token gerekiyor.",
                cancellationToken);
            return null;
        }

        if (result.BoxId != boxId
            || result.TenantId != _boxOptions.TenantId
            || result.OrganizationUnitId != _boxOptions.OrganizationUnitId
            || string.IsNullOrWhiteSpace(result.Credential))
        {
            await MarkReprovisionRequiredAsync(
                "Enrollment cevabındaki kiracı veya şube kapsamı yerel yapılandırmayla eşleşmiyor.",
                cancellationToken);
            return null;
        }

        var identity = new BranchBoxIdentity
        {
            BoxId = result.BoxId,
            TenantId = _boxOptions.TenantId,
            OrganizationUnitId = _boxOptions.OrganizationUnitId,
            Credential = result.Credential,
            ProvisionedAt = _timeProvider.GetUtcNow().UtcDateTime,
            ActivationPending = result.Status != BranchBoxStatus.Active
        };
        await _identityStore.SaveAsync(identity, cancellationToken);
        TryDeleteEnrollmentToken();
        return identity;
    }

    private async Task MarkReprovisionRequiredAsync(string reason, CancellationToken cancellationToken)
    {
        Directory.CreateDirectory(_paths.IdentityDirectory);
        await File.WriteAllTextAsync(_paths.ReprovisionRequiredPath, reason, cancellationToken);
    }

    private void TryDeleteEnrollmentToken()
    {
        try
        {
            if (File.Exists(_paths.EnrollmentTokenPath))
            {
                File.Delete(_paths.EnrollmentTokenPath);
            }
        }
        catch (IOException)
        {
            // Kimlik kalıcılaştı; token bir sonraki turda tekrar temizlenecek.
        }
    }

    private static string SafeError(Exception exception) =>
        exception switch
        {
            HttpRequestException { StatusCode: { } statusCode } => $"Bulut HTTP hatası: {(int)statusCode}",
            HttpRequestException => "Buluta bağlanılamadı",
            TaskCanceledException => "Bulut isteği zaman aşımına uğradı",
            _ => $"Bulut ajanı hatası: {exception.GetType().Name}"
        };

    private static string Truncate(string value, int maximumLength) =>
        value.Length <= maximumLength ? value : value[..maximumLength];
}

public sealed class BranchBoxCloudRunResult
{
    private BranchBoxCloudRunResult(BranchBoxCloudRunStatus status, string? error = null)
    {
        Status = status;
        Error = error;
    }

    public BranchBoxCloudRunStatus Status { get; }
    public string? Error { get; }
    public bool IsSuccess => Status == BranchBoxCloudRunStatus.Success;

    public static BranchBoxCloudRunResult Success() => new(BranchBoxCloudRunStatus.Success);
    public static BranchBoxCloudRunResult NotProvisioned() => new(BranchBoxCloudRunStatus.NotProvisioned);
    public static BranchBoxCloudRunResult ReprovisionRequired() => new(BranchBoxCloudRunStatus.ReprovisionRequired);
    public static BranchBoxCloudRunResult Rejected() => new(BranchBoxCloudRunStatus.Rejected);
    public static BranchBoxCloudRunResult Revoked() => new(BranchBoxCloudRunStatus.Revoked);
    public static BranchBoxCloudRunResult TransientFailure(string error) => new(BranchBoxCloudRunStatus.TransientFailure, error);
}

public enum BranchBoxCloudRunStatus
{
    Success,
    NotProvisioned,
    TransientFailure,
    Rejected,
    ReprovisionRequired,
    Revoked
}
