using System.Text.Json;

namespace Restaurant.BranchBox.Updater;

public sealed class FileUpdateMaintenanceGuard : IUpdateMaintenanceGuard
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true
    };

    private readonly string _path;

    public FileUpdateMaintenanceGuard(string path)
    {
        _path = Path.GetFullPath(path);
    }

    public async Task EnterAsync(
        Guid operationId,
        string targetVersion,
        CancellationToken cancellationToken = default)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
        var temporaryPath = _path + ".tmp";
        try
        {
            await using (var stream = new FileStream(
                             temporaryPath,
                             FileMode.Create,
                             FileAccess.Write,
                             FileShare.None,
                             4096,
                             FileOptions.Asynchronous | FileOptions.WriteThrough))
            {
                await JsonSerializer.SerializeAsync(
                    stream,
                    new MaintenanceState(operationId, targetVersion, DateTimeOffset.UtcNow),
                    JsonOptions,
                    cancellationToken);
                await stream.FlushAsync(cancellationToken);
            }

            File.Move(temporaryPath, _path, overwrite: true);
        }
        finally
        {
            if (File.Exists(temporaryPath))
            {
                File.Delete(temporaryPath);
            }
        }
    }

    public Task ExitAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (File.Exists(_path))
        {
            File.Delete(_path);
        }

        return Task.CompletedTask;
    }

    private sealed record MaintenanceState(
        Guid OperationId,
        string TargetVersion,
        DateTimeOffset EnteredAtUtc);
}

public sealed class NoOpUpdatePhaseObserver : IUpdatePhaseObserver
{
    public static NoOpUpdatePhaseObserver Instance { get; } = new();

    private NoOpUpdatePhaseObserver()
    {
    }

    public Task OnPersistedAsync(UpdatePhase phase, CancellationToken cancellationToken = default) =>
        Task.CompletedTask;
}

public sealed class FileUpdatePhasePause : IUpdatePhaseObserver
{
    private readonly UpdatePhase _phase;
    private readonly string _readyPath;

    public FileUpdatePhasePause(UpdatePhase phase, string stateDirectory)
    {
        if (phase is not UpdatePhase.Verified
            and not UpdatePhase.Staged
            and not UpdatePhase.BackedUp
            and not UpdatePhase.Migrated
            and not UpdatePhase.Activated)
        {
            throw new ArgumentOutOfRangeException(nameof(phase), phase, "Tatbikat için desteklenmeyen update fazı.");
        }

        _phase = phase;
        _readyPath = Path.Combine(Path.GetFullPath(stateDirectory), $"drill-ready-{phase}.json");
        if (File.Exists(_readyPath))
        {
            File.Delete(_readyPath);
        }
    }

    public async Task OnPersistedAsync(UpdatePhase phase, CancellationToken cancellationToken = default)
    {
        if (phase != _phase)
        {
            return;
        }

        Directory.CreateDirectory(Path.GetDirectoryName(_readyPath)!);
        var temporaryPath = _readyPath + ".tmp";
        try
        {
            await using (var stream = new FileStream(
                             temporaryPath,
                             FileMode.Create,
                             FileAccess.Write,
                             FileShare.None,
                             4096,
                             FileOptions.Asynchronous | FileOptions.WriteThrough))
            {
                await JsonSerializer.SerializeAsync(
                    stream,
                    new
                    {
                        phase = phase.ToString(),
                        processId = Environment.ProcessId,
                        readyAtUtc = DateTimeOffset.UtcNow
                    },
                    cancellationToken: cancellationToken);
                await stream.FlushAsync(cancellationToken);
            }

            File.Move(temporaryPath, _readyPath, overwrite: true);
        }
        finally
        {
            if (File.Exists(temporaryPath))
            {
                File.Delete(temporaryPath);
            }
        }

        await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
    }
}
