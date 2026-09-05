namespace Restaurant.BranchBox.Bootstrapper;

public sealed record BootstrapperOptions(string RootPath)
{
    public string ActiveReleasePath => Path.Combine(RootPath, "active-release.json");

    public string ReleasesPath => Path.Combine(RootPath, "releases");

    public string ConfigPath => Path.Combine(RootPath, "config", "appsettings.json");

    public string MaintenancePath => Path.Combine(RootPath, "state", "update-maintenance.json");

    public string ShutdownPipeName => "Restaurant.BranchBox.Shutdown";

    public TimeSpan GracefulShutdownTimeout => TimeSpan.FromSeconds(30);
}
