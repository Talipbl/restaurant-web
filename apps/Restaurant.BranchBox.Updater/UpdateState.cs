using System.Text.Json;

namespace Restaurant.BranchBox.Updater;

public enum UpdatePhase
{
    Downloaded = 0,
    Verified = 1,
    Staged = 2,
    BackedUp = 3,
    Migrated = 4,
    Activated = 5,
    Healthy = 6,
    RolledBack = 7,
    Failed = 8
}

public enum RollbackPhase
{
    None = 0,
    Requested = 1,
    ServiceStopped = 2,
    DatabaseRestored = 3,
    Activated = 4,
    Healthy = 5
}

public sealed class BranchBoxUpdateState
{
    public Guid OperationId { get; set; } = Guid.NewGuid();

    public required string PackagePath { get; set; }

    public required string TargetVersion { get; set; }

    public string? PreviousVersion { get; set; }

    public string? PreviousSchemaVersion { get; set; }

    public string? TargetSchemaVersion { get; set; }

    public string? ReleasePath { get; set; }

    public string? BackupPath { get; set; }

    public UpdatePhase Phase { get; set; }

    public RollbackPhase RollbackPhase { get; set; }

    public DateTimeOffset UpdatedAtUtc { get; set; }

    public string? LastError { get; set; }

    public DateTimeOffset? RolledBackAtUtc { get; set; }
}

public interface IUpdateJournal
{
    Task<BranchBoxUpdateState?> LoadAsync(CancellationToken cancellationToken = default);

    Task SaveAsync(BranchBoxUpdateState state, CancellationToken cancellationToken = default);
}

public sealed class FileUpdateJournal : IUpdateJournal
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true
    };

    private readonly string _path;

    public FileUpdateJournal(string path)
    {
        _path = Path.GetFullPath(path);
    }

    public async Task<BranchBoxUpdateState?> LoadAsync(CancellationToken cancellationToken = default)
    {
        if (!File.Exists(_path))
        {
            return null;
        }

        await using var stream = File.OpenRead(_path);
        return await JsonSerializer.DeserializeAsync<BranchBoxUpdateState>(stream, JsonOptions, cancellationToken);
    }

    public async Task SaveAsync(BranchBoxUpdateState state, CancellationToken cancellationToken = default)
    {
        state.UpdatedAtUtc = DateTimeOffset.UtcNow;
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
                await JsonSerializer.SerializeAsync(stream, state, JsonOptions, cancellationToken);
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
}
