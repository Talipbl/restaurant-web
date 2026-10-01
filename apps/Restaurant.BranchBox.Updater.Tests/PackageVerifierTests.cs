using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using Restaurant.BranchBox.Updater.Packages;
using Restaurant.Devices.Packaging;
using Shouldly;
using Xunit;

namespace Restaurant.BranchBox.Updater.Tests;

public sealed class PackageVerifierTests
{
    [Fact]
    public async Task Degistirilen_Payload_Reddedilmeli()
    {
        using var fixture = new PackageFixture();
        var packagePath = await fixture.CreatePackageAsync();
        var verifier = new BranchBoxPackageVerifier(fixture.KeyStore);

        (await verifier.VerifyAsync(packagePath)).Manifest.Version.ShouldBe("2.0.0");

        using (var archive = ZipFile.Open(packagePath, ZipArchiveMode.Update))
        {
            var entry = archive.GetEntry("payload/Restaurant.BranchBox.exe")!;
            entry.Delete();
            entry = archive.CreateEntry("payload/Restaurant.BranchBox.exe");
            await using var writer = new StreamWriter(entry.Open());
            await writer.WriteAsync("degistirildi");
        }

        await Should.ThrowAsync<CryptographicException>(() => verifier.VerifyAsync(packagePath));
    }

    [Fact]
    public async Task Degistirilen_Manifest_Imza_Dogrulamasindan_Gecmemeli()
    {
        using var fixture = new PackageFixture();
        var packagePath = await fixture.CreatePackageAsync();
        using (var archive = ZipFile.Open(packagePath, ZipArchiveMode.Update))
        {
            var entry = archive.GetEntry("manifest.json")!;
            entry.Delete();
            entry = archive.CreateEntry("manifest.json");
            await using var writer = new StreamWriter(entry.Open());
            // Kimlik BOZULMADAN bırakılır: reddin sebebi eksik alan değil, imzanın tutmaması olmalı.
            await writer.WriteAsync("{\"version\":\"99.0.0\",\"signingKeyId\":\"test\"}");
        }

        var verifier = new BranchBoxPackageVerifier(fixture.KeyStore);
        await Should.ThrowAsync<CryptographicException>(() => verifier.VerifyAsync(packagePath));
    }

    /// <summary>Kimliği hiç bildirmeyen manifest, denenecek anahtar bırakmadığı için reddedilir.</summary>
    [Fact]
    public async Task Kimlik_Bildirmeyen_Manifest_Reddedilmeli()
    {
        using var fixture = new PackageFixture();
        var packagePath = await fixture.CreatePackageAsync();
        using (var archive = ZipFile.Open(packagePath, ZipArchiveMode.Update))
        {
            var entry = archive.GetEntry("manifest.json")!;
            entry.Delete();
            entry = archive.CreateEntry("manifest.json");
            await using var writer = new StreamWriter(entry.Open());
            await writer.WriteAsync("{\"version\":\"2.0.0\"}");
        }

        await Should.ThrowAsync<InvalidDataException>(() =>
            new BranchBoxPackageVerifier(fixture.KeyStore).VerifyAsync(packagePath));
    }

    [Theory]
    [InlineData("2.0.0")]
    [InlineData("3.0.0")]
    public void Downgrade_ve_Ayni_Surum_Reddedilmeli(string currentVersion)
    {
        var manifest = new BranchBoxPackageManifest
        {
            PackageId = "restaurant-branchbox",
            Version = "2.0.0",
            RuntimeIdentifier = "win-x64",
            TargetSchemaVersion = "schema-2",
            PayloadSha256 = new string('0', 64),
            PublishedAtUtc = DateTimeOffset.UtcNow,
            SigningKeyId = "test"
        };

        Should.Throw<InvalidOperationException>(() => manifest.EnsureCanUpgradeFrom(currentVersion));
    }

    [Fact]
    public async Task Paket_Dizin_Disina_Dosya_Yazamamali()
    {
        using var fixture = new PackageFixture();
        var packagePath = Path.Combine(fixture.RootPath, "traversal.zip");
        using (var archive = ZipFile.Open(packagePath, ZipArchiveMode.Create))
        {
            archive.CreateEntry("payload/../escape.txt");
            archive.CreateEntry("manifest.json");
            archive.CreateEntry("manifest.sig");
        }

        var verifier = new BranchBoxPackageVerifier(fixture.KeyStore);
        await Should.ThrowAsync<InvalidDataException>(() => verifier.VerifyAsync(packagePath));
    }

    /* ========================================
     * İMZALAMA ANAHTARI KİMLİĞİ (signingKeyId)
     * ======================================== */

    /// <summary>
    /// Kutuda tanımlı olmayan bir kimlikle imzalanmış paket reddedilir. Kimlik doğrulanmasaydı
    /// paket, kutunun tek sabit anahtarıyla denenip imza tutmadığı için yine reddedilirdi - ama
    /// ret sebebi "bu anahtarı tanımıyorum" değil "imza bozuk" olurdu ve rotasyon hatası ile
    /// saldırı ayırt edilemezdi.
    /// </summary>
    [Fact]
    public async Task Tanimsiz_Anahtarla_Imzalanan_Paket_Reddedilmeli()
    {
        using var fixture = new PackageFixture();
        var packagePath = await fixture.CreatePackageSignedByAsync("yabanci-anahtar", trustKey: false);

        var exception = await Should.ThrowAsync<CryptographicException>(() =>
            new BranchBoxPackageVerifier(fixture.KeyStore).VerifyAsync(packagePath));

        exception.Message.ShouldContain("yabanci-anahtar");
    }

    /// <summary>
    /// Asıl açık buydu: paket TANIMLI bir anahtarla imzalanıp manifestte BAŞKA bir kimlik
    /// bildirebiliyordu ve kimlik hiç okunmadığı için doğrulama geçiyordu. Artık doğrulayan
    /// anahtar bildirilen kimlikten seçildiği için imza tutmuyor.
    /// </summary>
    [Fact]
    public async Task Bildirilen_Kimlik_Imzalayan_Anahtarla_Eslesmeli()
    {
        using var fixture = new PackageFixture();
        await fixture.CreatePackageSignedByAsync("ikinci-anahtar", trustKey: true, packageName: "ikinci.zip");

        // Paket kutuda TANIMLI "test" anahtarıyla imzalandı ama manifest "ikinci-anahtar" diyor.
        var packagePath = await fixture.CreatePackageClaimingKeyIdAsync("ikinci-anahtar");

        await Should.ThrowAsync<CryptographicException>(() =>
            new BranchBoxPackageVerifier(fixture.KeyStore).VerifyAsync(packagePath));
    }

    /// <summary>
    /// Rotasyonun çalışması gereken hâl: iki anahtar dizinde yan yana durur ve her ikisiyle
    /// imzalanmış paketler kabul edilir. Tek sabit anahtar modeli bunu imkânsız kılardı.
    /// </summary>
    [Fact]
    public async Task Rotasyonda_Iki_Anahtar_Birlikte_Kabul_Edilmeli()
    {
        using var fixture = new PackageFixture();
        var oldKeyPackage = await fixture.CreatePackageAsync();
        var newKeyPackage = await fixture.CreatePackageSignedByAsync("release-2027", trustKey: true);

        var verifier = new BranchBoxPackageVerifier(fixture.KeyStore);

        (await verifier.VerifyAsync(oldKeyPackage)).Manifest.SigningKeyId.ShouldBe("test");
        (await verifier.VerifyAsync(newKeyPackage)).Manifest.SigningKeyId.ShouldBe("release-2027");
    }

    /// <summary>
    /// Kimlik aynı zamanda dosya adı olduğu için dizin dışına çıkma denemesi biçim kontrolünde
    /// durur; dosya sistemine hiç sorulmaz.
    /// </summary>
    [Theory]
    [InlineData("../../etc/anahtar")]
    [InlineData("..")]
    [InlineData("anahtar/alt")]
    [InlineData("C:\\anahtar")]
    [InlineData("")]
    public void Gecersiz_Anahtar_Kimligi_Dosya_Sistemine_Ulasmamali(string keyId)
    {
        using var fixture = new PackageFixture();

        Should.Throw<InvalidDataException>(() => fixture.KeyStore.Load(keyId));
    }

    /// <summary>Anahtarsız bir kurulum, ilk paket gelene kadar beklemeden açılışta anlaşılmalı.</summary>
    [Fact]
    public void Anahtarsiz_Kurulum_Acilista_Reddedilmeli()
    {
        using var fixture = new PackageFixture();
        var emptyStore = new DirectorySigningKeyStore(Path.Combine(fixture.RootPath, "bos-anahtarlar"));

        Should.Throw<InvalidOperationException>(emptyStore.EnsureAnyKeyExists);
    }

    private sealed class PackageFixture : IDisposable
    {
        public PackageFixture()
        {
            RootPath = Path.Combine(Path.GetTempPath(), "branchbox-package-test-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(RootPath);
            Directory.CreateDirectory(PayloadPath);
            Directory.CreateDirectory(KeysPath);
            File.WriteAllText(Path.Combine(PayloadPath, "Restaurant.BranchBox.exe"), "surum-2");

            using var rsa = RSA.Create(2048);
            File.WriteAllText(PrivateKeyPath, rsa.ExportRSAPrivateKeyPem());
            File.WriteAllText(Path.Combine(KeysPath, "test.pem"), rsa.ExportRSAPublicKeyPem());

            var manifest = new BranchBoxPackageManifest
            {
                PackageId = "restaurant-branchbox",
                Version = "2.0.0",
                RuntimeIdentifier = "win-x64",
                TargetSchemaVersion = "20260905000000_Test",
                PayloadSha256 = new string('0', 64),
                PublishedAtUtc = DateTimeOffset.UtcNow,
                SigningKeyId = "test"
            };
            File.WriteAllText(ManifestPath, JsonSerializer.Serialize(manifest, new JsonSerializerOptions(JsonSerializerDefaults.Web)));
        }

        public string RootPath { get; }

        public string PayloadPath => Path.Combine(RootPath, "payload");

        public string ManifestPath => Path.Combine(RootPath, "manifest.json");

        public string PrivateKeyPath => Path.Combine(RootPath, "private.pem");

        /// <summary>Kutunun kabul ettiği anahtarların dizini; dosya adı keyId'dir.</summary>
        public string KeysPath => Path.Combine(RootPath, "keys");

        public DirectorySigningKeyStore KeyStore => new(KeysPath);

        public async Task<string> CreatePackageAsync()
        {
            var path = Path.Combine(RootPath, "package.zip");
            await BranchBoxPackageBuilder.CreateAsync(PayloadPath, ManifestPath, PrivateKeyPath, path);
            return path;
        }

        /// <summary>Farklı bir anahtar çifti üretir; kutuya yalnızca istenirse tanıtılır.</summary>
        public async Task<string> CreatePackageSignedByAsync(
            string signingKeyId,
            bool trustKey,
            string packageName = "package-other.zip")
        {
            using var rsa = RSA.Create(2048);
            var privateKeyPath = Path.Combine(RootPath, signingKeyId + "-private.pem");
            await File.WriteAllTextAsync(privateKeyPath, rsa.ExportRSAPrivateKeyPem());
            if (trustKey)
            {
                await File.WriteAllTextAsync(
                    Path.Combine(KeysPath, signingKeyId + ".pem"),
                    rsa.ExportRSAPublicKeyPem());
            }

            var manifestPath = Path.Combine(RootPath, signingKeyId + "-manifest.json");
            await File.WriteAllTextAsync(manifestPath, BuildManifestJson(signingKeyId));

            var path = Path.Combine(RootPath, packageName);
            await BranchBoxPackageBuilder.CreateAsync(PayloadPath, manifestPath, privateKeyPath, path);
            return path;
        }

        /// <summary>Kutuda TANIMLI anahtarla imzalar ama manifestte BAŞKA bir kimlik bildirir.</summary>
        public async Task<string> CreatePackageClaimingKeyIdAsync(string claimedKeyId)
        {
            var manifestPath = Path.Combine(RootPath, "claimed-manifest.json");
            await File.WriteAllTextAsync(manifestPath, BuildManifestJson(claimedKeyId));

            var path = Path.Combine(RootPath, "package-claimed.zip");
            await BranchBoxPackageBuilder.CreateAsync(PayloadPath, manifestPath, PrivateKeyPath, path);
            return path;
        }

        private static string BuildManifestJson(string signingKeyId)
        {
            return JsonSerializer.Serialize(
                new BranchBoxPackageManifest
                {
                    PackageId = "restaurant-branchbox",
                    Version = "2.0.0",
                    RuntimeIdentifier = "win-x64",
                    TargetSchemaVersion = "20260905000000_Test",
                    PayloadSha256 = new string('0', 64),
                    PublishedAtUtc = DateTimeOffset.UtcNow,
                    SigningKeyId = signingKeyId
                },
                new JsonSerializerOptions(JsonSerializerDefaults.Web));
        }

        public void Dispose()
        {
            if (Directory.Exists(RootPath))
            {
                Directory.Delete(RootPath, recursive: true);
            }
        }
    }
}
