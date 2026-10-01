using Restaurant.Devices.Packaging;
using System.IO.Compression;

namespace Restaurant.BranchBox.Updater.Packages;

public interface IReleaseStager
{
    Task<string> StageAsync(VerifiedBranchBoxPackage package, CancellationToken cancellationToken = default);
}

public sealed class ReleaseStager : IReleaseStager
{
    private readonly string _releasesPath;

    public ReleaseStager(string releasesPath)
    {
        _releasesPath = Path.GetFullPath(releasesPath);
        Directory.CreateDirectory(_releasesPath);
    }

    public async Task<string> StageAsync(
        VerifiedBranchBoxPackage package,
        CancellationToken cancellationToken = default)
    {
        var releasePath = ResolveChildPath(package.Manifest.Version);
        if (Directory.Exists(releasePath))
        {
            var existingHash = await PackagePayloadHasher.ComputeDirectoryAsync(releasePath, cancellationToken);
            if (!string.Equals(existingHash, package.Manifest.PayloadSha256, StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidDataException(
                    $"{package.Manifest.Version} sürüm dizini var fakat paket hash'iyle eşleşmiyor.");
            }

            return releasePath;
        }

        var stagingPath = ResolveChildPath(package.Manifest.Version + ".staging");
        if (Directory.Exists(stagingPath))
        {
            Directory.Delete(stagingPath, recursive: true);
        }

        Directory.CreateDirectory(stagingPath);
        try
        {
            using var archive = ZipFile.OpenRead(package.PackagePath);
            foreach (var entry in archive.Entries.Where(entry =>
                         PackagePayloadHasher.Normalize(entry.FullName).StartsWith("payload/", StringComparison.Ordinal) &&
                         !entry.FullName.EndsWith('/')))
            {
                var relative = PackagePayloadHasher.Normalize(entry.FullName)["payload/".Length..];
                var destination = Path.GetFullPath(Path.Combine(stagingPath, relative));
                EnsureUnderRoot(destination, stagingPath);
                Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
                await using var input = entry.Open();
                await using var output = File.Create(destination);
                await input.CopyToAsync(output, cancellationToken);
            }

            var stagedHash = await PackagePayloadHasher.ComputeDirectoryAsync(stagingPath, cancellationToken);
            if (!string.Equals(stagedHash, package.Manifest.PayloadSha256, StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidDataException("Stage edilen release paket hash'iyle eşleşmiyor.");
            }

            Directory.Move(stagingPath, releasePath);
            return releasePath;
        }
        catch
        {
            if (Directory.Exists(stagingPath))
            {
                Directory.Delete(stagingPath, recursive: true);
            }

            throw;
        }
    }

    private string ResolveChildPath(string name)
    {
        var path = Path.GetFullPath(Path.Combine(_releasesPath, name));
        EnsureUnderRoot(path, _releasesPath);
        return path;
    }

    private static void EnsureUnderRoot(string path, string root)
    {
        var normalizedRoot = Path.TrimEndingDirectorySeparator(Path.GetFullPath(root)) + Path.DirectorySeparatorChar;
        if (!path.StartsWith(normalizedRoot, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidDataException($"Hedef release kökünün dışında: {path}.");
        }
    }
}
