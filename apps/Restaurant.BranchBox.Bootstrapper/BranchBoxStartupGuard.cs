namespace Restaurant.BranchBox.Bootstrapper;

public sealed class BranchBoxStartupGuard(BootstrapperOptions options)
{
    public bool IsBlocked => File.Exists(options.MaintenancePath);
}
