using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;

namespace Restaurant.BranchBox.Updater.Packages;

public static class PackagePayloadHasher
{
    public static async Task<string> ComputeDirectoryAsync(
        string payloadDirectory,
        CancellationToken cancellationToken = default)
    {
        var root = Path.GetFullPath(payloadDirectory);
        var files = Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories)
            .Select(path => new
            {
                FullPath = path,
                RelativePath = Path.GetRelativePath(root, path).Replace('\\', '/')
            })
            .OrderBy(file => file.RelativePath, StringComparer.Ordinal)
            .ToList();

        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        foreach (var file in files)
        {
            await AppendAsync(
                hash,
                file.RelativePath,
                new FileInfo(file.FullPath).Length,
                () => File.OpenRead(file.FullPath),
                cancellationToken);
        }

        return Convert.ToHexString(hash.GetHashAndReset()).ToLowerInvariant();
    }

    public static async Task<string> ComputeArchiveAsync(
        IEnumerable<System.IO.Compression.ZipArchiveEntry> entries,
        CancellationToken cancellationToken = default)
    {
        var payloadEntries = entries
            .Where(entry => Normalize(entry.FullName).StartsWith("payload/", StringComparison.Ordinal) &&
                            !entry.FullName.EndsWith('/'))
            .Select(entry => new
            {
                Entry = entry,
                RelativePath = Normalize(entry.FullName)["payload/".Length..]
            })
            .OrderBy(item => item.RelativePath, StringComparer.Ordinal)
            .ToList();

        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        foreach (var item in payloadEntries)
        {
            await AppendAsync(
                hash,
                item.RelativePath,
                item.Entry.Length,
                item.Entry.Open,
                cancellationToken);
        }

        return Convert.ToHexString(hash.GetHashAndReset()).ToLowerInvariant();
    }

    private static async Task AppendAsync(
        IncrementalHash hash,
        string relativePath,
        long length,
        Func<Stream> open,
        CancellationToken cancellationToken)
    {
        var pathBytes = Encoding.UTF8.GetBytes(relativePath);
        hash.AppendData(pathBytes);
        hash.AppendData([0]);

        Span<byte> lengthBytes = stackalloc byte[sizeof(long)];
        BinaryPrimitives.WriteInt64LittleEndian(lengthBytes, length);
        hash.AppendData(lengthBytes);

        await using var stream = open();
        var buffer = new byte[81920];
        int read;
        while ((read = await stream.ReadAsync(buffer, cancellationToken)) > 0)
        {
            hash.AppendData(buffer.AsSpan(0, read));
        }
    }

    internal static string Normalize(string path)
    {
        return path.Replace('\\', '/');
    }
}
