namespace Restaurant.BranchBox.Updater;

public interface IBranchBoxServiceController
{
    Task StopAsync(CancellationToken cancellationToken = default);

    Task StartAsync(CancellationToken cancellationToken = default);
}

public interface IBranchBoxDatabaseUpdater
{
    Task EnsureQuiescentAsync(CancellationToken cancellationToken = default);

    Task<string?> GetCurrentSchemaVersionAsync(CancellationToken cancellationToken = default);

    Task BackupAsync(string backupPath, CancellationToken cancellationToken = default);

    Task RestoreAsync(string backupPath, CancellationToken cancellationToken = default);
}

public interface IBranchBoxMigrationRunner
{
    Task MigrateAsync(
        string releasePath,
        string expectedSchemaVersion,
        CancellationToken cancellationToken = default);
}

public interface IBranchBoxHealthProbe
{
    Task<bool> IsHealthyAsync(CancellationToken cancellationToken = default);
}

public interface IActiveReleaseStore
{
    Task<string?> GetActiveVersionAsync(CancellationToken cancellationToken = default);

    Task ActivateAsync(string version, CancellationToken cancellationToken = default);
}

public interface IUpdateMaintenanceGuard
{
    Task EnterAsync(
        Guid operationId,
        string targetVersion,
        CancellationToken cancellationToken = default);

    Task ExitAsync(CancellationToken cancellationToken = default);
}

public interface IUpdatePhaseObserver
{
    Task OnPersistedAsync(UpdatePhase phase, CancellationToken cancellationToken = default);
}
