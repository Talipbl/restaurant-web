using Shouldly;
using Xunit;

namespace Restaurant.BranchBox.Bootstrapper.Tests;

public sealed class BootstrapperMaintenanceGuardTests
{
    [Fact]
    public void Bakim_Isareti_Varken_Baslangici_Engellemeli_ve_Silinince_Izin_Vermeli()
    {
        var root = Path.Combine(Path.GetTempPath(), "branchbox-startup-guard-" + Guid.NewGuid().ToString("N"));
        var options = new BootstrapperOptions(root);
        Directory.CreateDirectory(Path.GetDirectoryName(options.MaintenancePath)!);

        try
        {
            var guard = new BranchBoxStartupGuard(options);
            guard.IsBlocked.ShouldBeFalse();

            File.WriteAllText(options.MaintenancePath, "{}");
            guard.IsBlocked.ShouldBeTrue();

            File.Delete(options.MaintenancePath);
            guard.IsBlocked.ShouldBeFalse();
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }
}
