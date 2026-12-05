using Restaurant.Sync.Runtime;

namespace Restaurant.Sync.Tests.Protocol;

/// <summary>Kutunun yazılım sürümünün test ikizi; test sürümü değiştirerek güncellemeyi taklit eder.</summary>
public sealed class FakeBranchBoxSoftwareVersionProvider : IBranchBoxSoftwareVersionProvider
{
    public string Version { get; set; } = "test-1.0";
}
