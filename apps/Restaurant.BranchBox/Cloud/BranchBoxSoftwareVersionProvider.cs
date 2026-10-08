using Restaurant.Sync.Runtime;

namespace Restaurant.BranchBox.Cloud;

/// <summary>Kutu uygulamasının derleme sürümü; heartbeat'te bildirilen sürümle aynı kaynaktır.</summary>
public sealed class BranchBoxSoftwareVersionProvider : IBranchBoxSoftwareVersionProvider
{
    private readonly BranchBoxRuntimeInfo _runtimeInfo;

    public BranchBoxSoftwareVersionProvider(BranchBoxRuntimeInfo runtimeInfo) => _runtimeInfo = runtimeInfo;

    public string Version => _runtimeInfo.Version;
}
