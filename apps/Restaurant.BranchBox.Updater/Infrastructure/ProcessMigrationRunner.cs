namespace Restaurant.BranchBox.Updater.Infrastructure;

public sealed class ProcessMigrationRunner : IBranchBoxMigrationRunner
{
    private readonly string _configPath;
    private readonly TimeSpan _timeout;

    public ProcessMigrationRunner(string configPath, TimeSpan timeout)
    {
        _configPath = Path.GetFullPath(configPath);
        _timeout = timeout;
    }

    public Task MigrateAsync(
        string releasePath,
        string expectedSchemaVersion,
        CancellationToken cancellationToken = default)
    {
        releasePath = Path.GetFullPath(releasePath);
        var executable = Path.Combine(releasePath, "Restaurant.BranchBox.exe");
        if (!File.Exists(executable))
        {
            throw new FileNotFoundException("BranchBox migration executable bulunamadı.", executable);
        }

        return ProcessRunner.RunAsync(
            executable,
            ["--migrate-database", "--expected-schema", expectedSchemaVersion],
            releasePath,
            new Dictionary<string, string?>
            {
                ["RESTAURANT_BRANCHBOX_CONFIG"] = _configPath
            },
            _timeout,
            cancellationToken);
    }
}
