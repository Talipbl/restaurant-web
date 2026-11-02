using System.Security.Cryptography;
using System.Text.Json;
using Restaurant.BranchBox.Updater.Packages;
using Restaurant.Devices.Packaging;
using Shouldly;
using Xunit;

namespace Restaurant.BranchBox.Updater.Tests;

/// <summary>
/// Anahtar değişimi (spec 0019): yeni açık anahtar, eski anahtarla imzalanmış bir güncellemenin
/// <c>trusted-keys/</c> klasöründe kutuya gelir; kutu yalnız sağlıklı güncellemeden sonra ekler.
/// </summary>
public sealed class TrustedKeyImporterTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "trusted-key-test-" + Guid.NewGuid().ToString("N"));

    private string ReleasePath => Path.Combine(_root, "release");

    private string KeysPath => Path.Combine(_root, "update-keys");

    public TrustedKeyImporterTests()
    {
        Directory.CreateDirectory(Path.Combine(ReleasePath, TrustedKeyImporter.FolderName));
        Directory.CreateDirectory(KeysPath);
    }

    [Fact]
    public void Should_Add_Missing_Keys_And_Keep_Existing()
    {
        File.WriteAllText(Path.Combine(KeysPath, "old.pem"), "kutudaki");
        WriteReleaseKey("old.pem", "paketteki");
        WriteReleaseKey("new.pem", PublicKeyPem());

        var imported = TrustedKeyImporter.ImportAfterUpdate(HealthyState(), KeysPath);

        imported.ShouldBe(["new"]);
        File.ReadAllText(Path.Combine(KeysPath, "old.pem")).ShouldBe("kutudaki");
        File.Exists(Path.Combine(KeysPath, "new.pem")).ShouldBeTrue();
    }

    [Theory]
    [InlineData(UpdatePhase.RolledBack)]
    [InlineData(UpdatePhase.Activated)]
    public void Should_Not_Import_When_Update_Is_Not_Healthy(UpdatePhase phase)
    {
        WriteReleaseKey("new.pem", PublicKeyPem());
        var state = HealthyState();
        state.Phase = phase;

        TrustedKeyImporter.ImportAfterUpdate(state, KeysPath).ShouldBeEmpty();

        Directory.EnumerateFiles(KeysPath).ShouldBeEmpty();
    }

    [Fact]
    public void Should_Skip_Private_Key_And_Invalid_Key_Id()
    {
        using var rsa = RSA.Create(2048);
        WriteReleaseKey("leak.pem", rsa.ExportRSAPrivateKeyPem());
        WriteReleaseKey("..bad.pem", PublicKeyPem());

        TrustedKeyImporter.ImportAfterUpdate(HealthyState(), KeysPath).ShouldBeEmpty();
    }

    /// <summary>Uçtan uca zincir: eklenen anahtarla imzalanan sonraki paket doğrulanır.</summary>
    [Fact]
    public async Task Imported_Key_Should_Verify_Next_Package()
    {
        using var newKey = RSA.Create(2048);
        WriteReleaseKey("next.pem", newKey.ExportSubjectPublicKeyInfoPem());
        var packagePath = await CreatePackageAsync(newKey, "next");
        var verifier = new BranchBoxPackageVerifier(new DirectorySigningKeyStore(KeysPath));

        await Should.ThrowAsync<CryptographicException>(() => verifier.VerifyAsync(packagePath));

        TrustedKeyImporter.ImportAfterUpdate(HealthyState(), KeysPath);

        (await verifier.VerifyAsync(packagePath)).Manifest.SigningKeyId.ShouldBe("next");
    }

    public void Dispose()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, recursive: true);
        }
    }

    private BranchBoxUpdateState HealthyState() => new()
    {
        PackagePath = "unused",
        TargetVersion = "2.0.0",
        ReleasePath = ReleasePath,
        Phase = UpdatePhase.Healthy
    };

    private void WriteReleaseKey(string fileName, string content) =>
        File.WriteAllText(Path.Combine(ReleasePath, TrustedKeyImporter.FolderName, fileName), content);

    private static string PublicKeyPem()
    {
        using var rsa = RSA.Create(2048);
        return rsa.ExportSubjectPublicKeyInfoPem();
    }

    private async Task<string> CreatePackageAsync(RSA signer, string keyId)
    {
        var payload = Path.Combine(_root, "payload");
        Directory.CreateDirectory(payload);
        await File.WriteAllTextAsync(Path.Combine(payload, "Restaurant.BranchBox.exe"), "surum-3");

        var manifestPath = Path.Combine(_root, "manifest.json");
        await File.WriteAllTextAsync(manifestPath, JsonSerializer.Serialize(new BranchBoxPackageManifest
        {
            PackageId = "restaurant-branchbox",
            Version = "3.0.0",
            RuntimeIdentifier = "win-x64",
            TargetSchemaVersion = "20260905000000_Test",
            PayloadSha256 = new string('0', 64),
            PublishedAtUtc = DateTimeOffset.UtcNow,
            SigningKeyId = keyId
        }, new JsonSerializerOptions(JsonSerializerDefaults.Web)));

        var privateKeyPath = Path.Combine(_root, keyId + "-private.pem");
        await File.WriteAllTextAsync(privateKeyPath, signer.ExportRSAPrivateKeyPem());

        var packagePath = Path.Combine(_root, "package.zip");
        await BranchBoxPackageBuilder.CreateAsync(payload, manifestPath, privateKeyPath, packagePath);
        return packagePath;
    }
}
