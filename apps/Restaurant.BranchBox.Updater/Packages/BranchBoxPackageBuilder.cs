using Restaurant.Devices.Packaging;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;

namespace Restaurant.BranchBox.Updater.Packages;

public static class BranchBoxPackageBuilder
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true
    };

    public static async Task CreateAsync(
        string payloadDirectory,
        string manifestTemplatePath,
        string privateKeyPath,
        string outputPath,
        CancellationToken cancellationToken = default)
    {
        payloadDirectory = Path.GetFullPath(payloadDirectory);
        var manifest = JsonSerializer.Deserialize<BranchBoxPackageManifest>(
                           await File.ReadAllBytesAsync(manifestTemplatePath, cancellationToken),
                           JsonOptions)
                       ?? throw new InvalidDataException("Manifest şablonu okunamadı.");

        manifest.PayloadSha256 = await PackagePayloadHasher.ComputeDirectoryAsync(
            payloadDirectory,
            cancellationToken);
        manifest.Validate();
        var manifestBytes = JsonSerializer.SerializeToUtf8Bytes(manifest, JsonOptions);

        using var rsa = RSA.Create();
        rsa.ImportFromPem(await File.ReadAllTextAsync(privateKeyPath, cancellationToken));
        var signature = rsa.SignData(
            manifestBytes,
            HashAlgorithmName.SHA256,
            RSASignaturePadding.Pss);

        outputPath = Path.GetFullPath(outputPath);
        Directory.CreateDirectory(Path.GetDirectoryName(outputPath)!);
        if (File.Exists(outputPath))
        {
            throw new IOException($"Release paketi zaten var ve üzerine yazılmayacak: {outputPath}.");
        }

        var temporaryPath = outputPath + ".tmp";
        if (File.Exists(temporaryPath))
        {
            File.Delete(temporaryPath);
        }

        try
        {
            using (var archive = ZipFile.Open(temporaryPath, ZipArchiveMode.Create))
            {
                await WriteEntryAsync(archive, "manifest.json", manifestBytes, cancellationToken);
                await WriteEntryAsync(archive, "manifest.sig", signature, cancellationToken);

                foreach (var file in Directory.EnumerateFiles(payloadDirectory, "*", SearchOption.AllDirectories)
                             .OrderBy(path => Path.GetRelativePath(payloadDirectory, path), StringComparer.Ordinal))
                {
                    var relative = Path.GetRelativePath(payloadDirectory, file).Replace('\\', '/');
                    var entry = archive.CreateEntry($"payload/{relative}", CompressionLevel.Optimal);
                    await using var input = File.OpenRead(file);
                    await using var output = entry.Open();
                    await input.CopyToAsync(output, cancellationToken);
                }
            }

            File.Move(temporaryPath, outputPath);
        }
        finally
        {
            if (File.Exists(temporaryPath))
            {
                File.Delete(temporaryPath);
            }
        }
    }

    private static async Task WriteEntryAsync(
        ZipArchive archive,
        string name,
        byte[] content,
        CancellationToken cancellationToken)
    {
        var entry = archive.CreateEntry(name, CompressionLevel.NoCompression);
        await using var stream = entry.Open();
        await stream.WriteAsync(content, cancellationToken);
    }
}
