using System.Text.Json;

namespace Restaurant.BranchBox.Updater;

public sealed class ActiveReleaseStore : IActiveReleaseStore
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    private readonly string _path;

    public ActiveReleaseStore(string path)
    {
        _path = Path.GetFullPath(path);
    }

    public async Task<string?> GetActiveVersionAsync(CancellationToken cancellationToken = default)
    {
        if (!File.Exists(_path))
        {
            return null;
        }

        await using var stream = File.OpenRead(_path);
        var pointer = await JsonSerializer.DeserializeAsync<ActiveReleasePointer>(
            stream,
            JsonOptions,
            cancellationToken: cancellationToken);
        return pointer?.Version;
    }

    public async Task ActivateAsync(string version, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(version) || version.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
        {
            throw new InvalidDataException("Aktif release sürümü geçersiz.");
        }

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
                    new ActiveReleasePointer(version, DateTimeOffset.UtcNow),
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

    private sealed record ActiveReleasePointer(string Version, DateTimeOffset ActivatedAtUtc);
}
