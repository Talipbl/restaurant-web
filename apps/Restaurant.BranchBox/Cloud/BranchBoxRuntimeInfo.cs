using System.Reflection;
using System.Runtime.InteropServices;

namespace Restaurant.BranchBox.Cloud;

public sealed class BranchBoxRuntimeInfo
{
    public string Version { get; } = typeof(Program).Assembly
        .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?
        .InformationalVersion ?? "unknown";

    public string OperatingSystem { get; } = RuntimeInformation.OSDescription;
}
