using Restaurant.Devices.Packaging;
using Restaurant.Devices.Rollout;

namespace Restaurant.BranchBox.Cloud.Rollout;

/// <summary>
/// bkz. REST-331 Faz 2 - kutunun yazılım hedefi hakkında bildiği her şey. Kalıcıdır: kutu yeniden
/// başladığında hangi teslimatı işlediğini, neyi buluta bildirdiğini unutmamalı — unutursa aynı
/// paketi yeniden indirir ya da aynı sonucu tekrar bildirir.
/// </summary>
public sealed class BranchBoxRolloutLocalState
{
    public long Sequence { get; set; }

    public bool IsEnabled { get; set; }

    public Guid? ReleaseId { get; set; }

    public string? TargetVersion { get; set; }

    public string? PackageSha256 { get; set; }

    public long PackageSizeBytes { get; set; }

    public string? SigningKeyId { get; set; }

    public bool IsSecurityRequired { get; set; }

    public DateTime? ApplyDeadline { get; set; }

    public string MaintenanceWindowStart { get; set; } = "03:00";

    public string MaintenanceWindowEnd { get; set; } = "05:00";

    public string TimeZone { get; set; } = "UTC";

    public DateTime? ExpiresAt { get; set; }

    /// <summary>Kutunun bu teslimat için vardığı durum.</summary>
    public BranchBoxSoftwareUpdateState? State { get; set; }

    public string? ErrorCode { get; set; }

    /// <summary>Paket bu sırada indirilip imzası doğrulandı ve istek yazıldı.</summary>
    public long PreparedSequence { get; set; }

    /* Buluta en son BAŞARIYLA bildirilen durum: aynı durum her turda yeniden gönderilmez. */

    public long ReportedSequence { get; set; }

    public BranchBoxSoftwareUpdateState? ReportedState { get; set; }

    public DateTime? LastPullAttemptAt { get; set; }

    public DateTime? LastPullSuccessAt { get; set; }

    public bool HasTarget => ReleaseId.HasValue && !string.IsNullOrWhiteSpace(TargetVersion);

    public bool IsSettled =>
        State is BranchBoxSoftwareUpdateState.Healthy
            or BranchBoxSoftwareUpdateState.RolledBack
            or BranchBoxSoftwareUpdateState.Blocked;

    public void ClearTarget()
    {
        ReleaseId = null;
        TargetVersion = null;
        PackageSha256 = null;
        PackageSizeBytes = 0;
        SigningKeyId = null;
        IsSecurityRequired = false;
        ApplyDeadline = null;
        State = null;
        ErrorCode = null;
        PreparedSequence = 0;
    }
}

public interface IBranchBoxRolloutStateStore
{
    Task<BranchBoxRolloutLocalState> ReadAsync(CancellationToken cancellationToken = default);

    Task SaveAsync(BranchBoxRolloutLocalState state, CancellationToken cancellationToken = default);
}

public sealed class FileBranchBoxRolloutStateStore : IBranchBoxRolloutStateStore
{
    public const string FileName = "rollout-state.json";

    private readonly string _path;
    private readonly ILogger<FileBranchBoxRolloutStateStore> _logger;

    public FileBranchBoxRolloutStateStore(BranchBoxPaths paths, ILogger<FileBranchBoxRolloutStateStore> logger)
    {
        _path = Path.Combine(paths.RolloutDirectory, FileName);
        _logger = logger;
    }

    /// <summary>
    /// Okunamayan dosya boş durum sayılır: en kötü sonuç paketin yeniden indirilmesi ve
    /// durumun yeniden bildirilmesidir; kutuyu rollout'suz bırakmak daha kötü olurdu.
    /// </summary>
    public async Task<BranchBoxRolloutLocalState> ReadAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            return await UpdateAgentFiles.ReadAsync<BranchBoxRolloutLocalState>(_path, cancellationToken)
                   ?? new BranchBoxRolloutLocalState();
        }
        catch (Exception exception) when (exception is IOException or System.Text.Json.JsonException)
        {
            _logger.LogWarning("Rollout durumu okunamadı, boş durumla devam ediliyor: {ExceptionType}",
                exception.GetType().Name);
            return new BranchBoxRolloutLocalState();
        }
    }

    public Task SaveAsync(BranchBoxRolloutLocalState state, CancellationToken cancellationToken = default) =>
        UpdateAgentFiles.WriteAtomicAsync(_path, state, cancellationToken);
}
