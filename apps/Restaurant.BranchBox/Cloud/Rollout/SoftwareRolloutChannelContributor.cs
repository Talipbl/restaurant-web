using Restaurant.Devices.ChannelHealth;
using Restaurant.Devices.Rollout;

namespace Restaurant.BranchBox.Cloud.Rollout;

/// <summary>
/// Heartbeat'in yazılım kanalı. Yetenek sürümü 0 bildiren eski kutu bu kanalda olgu üretmez ve
/// kanalı bulutta <c>Unknown</c> görünür; rapor sözleşmesi iki sürümde de aynıdır.
///
/// <para>
/// Uygulanan sürüm ÇALIŞAN sürümdür; hedefi bulut kendi sunduğu özetten bilir
/// (<c>RecordServedTargetAsync</c>). Yaş, son başarılı hedef çekişinden beri ölçülür: kutu
/// hedefini çekemiyorsa bulut bunu bayatlık olarak görür.
/// </para>
/// </summary>
public sealed class SoftwareRolloutChannelContributor : IBranchBoxHeartbeatChannelContributor
{
    private readonly IBranchBoxRolloutStateStore _stateStore;
    private readonly BranchBoxRuntimeInfo _runtimeInfo;
    private readonly TimeProvider _timeProvider;

    public SoftwareRolloutChannelContributor(
        IBranchBoxRolloutStateStore stateStore,
        BranchBoxRuntimeInfo runtimeInfo,
        TimeProvider timeProvider)
    {
        _stateStore = stateStore;
        _runtimeInfo = runtimeInfo;
        _timeProvider = timeProvider;
    }

    public BranchBoxChannel Channel => BranchBoxChannel.SoftwareRollout;

    public async Task<BranchBoxChannelReport?> CollectAsync(CancellationToken cancellationToken)
    {
        var state = await _stateStore.ReadAsync(cancellationToken);

        // Hiç yoklanmamış kanal "bilgi yok"tur (bulut ajanı kapalı kurulum), "hiç başarılı olmadı" değil.
        if (state.LastPullAttemptAt == null)
        {
            return null;
        }

        var now = _timeProvider.GetUtcNow().UtcDateTime;
        var isFailure = state.State is BranchBoxSoftwareUpdateState.Failed
            or BranchBoxSoftwareUpdateState.RolledBack
            or BranchBoxSoftwareUpdateState.Blocked;

        return new BranchBoxChannelReport
        {
            Channel = Channel,
            CapabilityVersion = 1,
            AppliedVersion = _runtimeInfo.Version,
            LastAttemptAt = state.LastPullAttemptAt,
            LastSuccessAt = state.LastPullSuccessAt,
            AgeSeconds = state.LastPullSuccessAt is { } success ? Math.Max(0, (long)(now - success).TotalSeconds) : null,
            PendingCount = state.HasTarget && !state.IsSettled ? 1 : 0,
            ErrorCode = isFailure ? state.ErrorCode ?? "Rollout:" + state.State : null,

            // Geri alınmış ya da engellenmiş kurulum kendiliğinden yeniden denenmez; müdahale ister.
            DeadLetterCount = state.State is BranchBoxSoftwareUpdateState.RolledBack
                or BranchBoxSoftwareUpdateState.Blocked ? 1 : 0
        };
    }
}
