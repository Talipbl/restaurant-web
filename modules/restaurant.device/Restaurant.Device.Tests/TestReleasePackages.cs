using Restaurant.Devices.Packaging;
using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using System.Text.Json;
using System.Threading.Tasks;

namespace Restaurant.Devices.Tests;

/// <summary>
/// bkz. REST-331 - release hattının ürettiği biçimde paket (<c>manifest.json</c> + <c>manifest.sig</c>
/// + <c>payload/</c>), GERÇEK RSA-PSS imzasıyla. Doğrulama updater'la aynı koddan geçtiği için
/// sahte bir doğrulayıcı tam da kırılabilecek yeri atlardı.
/// </summary>
public sealed class TestReleasePackages : IDisposable
{
    public const string KeyId = "release-test";

    public TestReleasePackages(string signingKeysPath)
    {
        SigningKey = RSA.Create(2048);
        File.WriteAllText(Path.Combine(signingKeysPath, KeyId + ".pem"), SigningKey.ExportSubjectPublicKeyInfoPem());
    }

    public RSA SigningKey { get; }

    public async Task<byte[]> BuildAsync(
        string version,
        RSA? signer = null,
        bool tamperPayload = false,
        string? minimumCurrentVersion = "2.0.0")
    {
        var payloadDirectory = Path.Combine(Path.GetTempPath(), "rest331-payload-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(payloadDirectory);

        try
        {
            var payloadFile = Path.Combine(payloadDirectory, "Restaurant.BranchBox.dll");
            await File.WriteAllTextAsync(payloadFile, "branchbox " + version);

            var manifest = new BranchBoxPackageManifest
            {
                PackageId = "restaurant-branchbox",
                Version = version,
                RuntimeIdentifier = "win-x64",
                MinimumCurrentVersion = minimumCurrentVersion,
                TargetSchemaVersion = "20260918000000_REST331",
                PayloadSha256 = await PackagePayloadHasher.ComputeDirectoryAsync(payloadDirectory),
                PublishedAtUtc = DateTimeOffset.UtcNow,
                SigningKeyId = KeyId
            };
            var manifestBytes = JsonSerializer.SerializeToUtf8Bytes(manifest, new JsonSerializerOptions(JsonSerializerDefaults.Web));
            var signature = (signer ?? SigningKey).SignData(manifestBytes, HashAlgorithmName.SHA256, RSASignaturePadding.Pss);

            using var output = new MemoryStream();
            using (var archive = new ZipArchive(output, ZipArchiveMode.Create, leaveOpen: true))
            {
                await WriteEntryAsync(archive, "manifest.json", manifestBytes);
                await WriteEntryAsync(archive, "manifest.sig", signature);
                await WriteEntryAsync(archive, "payload/Restaurant.BranchBox.dll",
                    File.ReadAllBytes(payloadFile).Concat(tamperPayload ? new byte[] { 0x42 } : []).ToArray());
            }

            return output.ToArray();
        }
        finally
        {
            Directory.Delete(payloadDirectory, recursive: true);
        }
    }

    public void Dispose() => SigningKey.Dispose();

    private static async Task WriteEntryAsync(ZipArchive archive, string name, byte[] content)
    {
        await using var stream = archive.CreateEntry(name).Open();
        await stream.WriteAsync(content);
    }
}
