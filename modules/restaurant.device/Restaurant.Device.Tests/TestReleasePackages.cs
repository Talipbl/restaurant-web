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
/// Release hattının ürettiği biçimde paket (<c>manifest.json</c> + <c>manifest.sig</c>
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

    /// <summary>
    /// <c>build-installer.ps1</c>'in ürettiği biçimde genel kurulum paketi: kök dosyalar, imzalı
    /// sürüm zipi <c>package/</c> altında ve kökte içerik listesi (<c>&lt;sha256&gt;  &lt;yol&gt;</c>, CRLF).
    /// </summary>
    public async Task<byte[]> BuildInstallerAsync(
        string version,
        InstallerTampering tampering = InstallerTampering.None,
        DateTimeOffset? publishedAt = null)
    {
        using var otherKey = tampering == InstallerTampering.UnknownSigner ? RSA.Create(2048) : null;
        var release = await BuildAsync(version, signer: otherKey, publishedAt: publishedAt);

        var files = new System.Collections.Generic.List<(string Name, byte[] Content)>
        {
            ("INSTALL.cmd", System.Text.Encoding.UTF8.GetBytes("@echo off")),
            ("README.txt", System.Text.Encoding.UTF8.GetBytes("kurulum " + version)),
            ("scripts/install.ps1", System.Text.Encoding.UTF8.GetBytes("# install")),
            ($"package/Restaurant.BranchBox-{version}-win-x64.zip", release)
        };

        var contentsList = string.Join("\r\n", files
            .OrderBy(x => x.Name, StringComparer.Ordinal)
            .Select(x => $"{Convert.ToHexString(SHA256.HashData(x.Content)).ToLowerInvariant()}  {x.Name}")) + "\r\n";

        if (tampering == InstallerTampering.ChangedFile)
        {
            files[1] = (files[1].Name, System.Text.Encoding.UTF8.GetBytes("değiştirildi"));
        }
        else if (tampering == InstallerTampering.UnlistedEntry)
        {
            files.Add(("scripts/extra.ps1", System.Text.Encoding.UTF8.GetBytes("# eklendi")));
        }

        using var output = new MemoryStream();
        using (var archive = new ZipArchive(output, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var (name, content) in files)
            {
                await WriteEntryAsync(archive, name, content);
            }

            await WriteEntryAsync(archive, "package-contents.sha256", System.Text.Encoding.UTF8.GetBytes(contentsList));
        }

        return output.ToArray();
    }

    public async Task<byte[]> BuildAsync(
        string version,
        RSA? signer = null,
        bool tamperPayload = false,
        string? minimumCurrentVersion = "2.0.0",
        DateTimeOffset? publishedAt = null,
        string signingKeyId = KeyId)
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
                PublishedAtUtc = publishedAt ?? DateTimeOffset.UtcNow,
                SigningKeyId = signingKeyId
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

    public enum InstallerTampering
    {
        None,

        /// <summary>Listeye yazıldıktan sonra değiştirilmiş dosya.</summary>
        ChangedFile,

        /// <summary>Zipte olup listede olmayan girdi.</summary>
        UnlistedEntry,

        /// <summary>İçteki sürüm zipi bulutun tanımadığı anahtarla imzalı.</summary>
        UnknownSigner
    }

    private static async Task WriteEntryAsync(ZipArchive archive, string name, byte[] content)
    {
        await using var stream = archive.CreateEntry(name).Open();
        await stream.WriteAsync(content);
    }
}
