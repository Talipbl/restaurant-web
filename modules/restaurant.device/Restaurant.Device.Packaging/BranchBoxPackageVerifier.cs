using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;

namespace Restaurant.Devices.Packaging;

public interface IBranchBoxPackageVerifier
{
    Task<VerifiedBranchBoxPackage> VerifyAsync(string packagePath, CancellationToken cancellationToken = default);
}

/// <summary>
/// bkz. REST-331 - bulut, host'un yüklediği paketi diske yazmadan updater'la AYNI kurallarla
/// doğrular. Akış aranabilir (seekable) olmalı; ZIP içindekiler dizinden okunur.
/// </summary>
public interface IBranchBoxPackageStreamVerifier
{
    Task<VerifiedBranchBoxManifest> VerifyAsync(Stream package, CancellationToken cancellationToken = default);
}

public sealed class BranchBoxPackageVerifier : IBranchBoxPackageVerifier, IBranchBoxPackageStreamVerifier
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    private readonly ISigningKeyStore _keyStore;

    public BranchBoxPackageVerifier(ISigningKeyStore keyStore)
    {
        _keyStore = keyStore;
    }

    public async Task<VerifiedBranchBoxPackage> VerifyAsync(
        string packagePath,
        CancellationToken cancellationToken = default)
    {
        packagePath = Path.GetFullPath(packagePath);
        using var archive = ZipFile.OpenRead(packagePath);
        var verified = await VerifyArchiveAsync(archive, cancellationToken);

        return new VerifiedBranchBoxPackage(packagePath, verified.Manifest, verified.ManifestBytes);
    }

    public async Task<VerifiedBranchBoxManifest> VerifyAsync(
        Stream package,
        CancellationToken cancellationToken = default)
    {
        using var archive = new ZipArchive(package, ZipArchiveMode.Read, leaveOpen: true);

        return await VerifyArchiveAsync(archive, cancellationToken);
    }

    private async Task<VerifiedBranchBoxManifest> VerifyArchiveAsync(
        ZipArchive archive,
        CancellationToken cancellationToken)
    {
        ValidateEntryPaths(archive.Entries);

        var manifestEntry = archive.GetEntry("manifest.json")
            ?? throw new InvalidDataException("Pakette manifest.json bulunamadı.");
        var signatureEntry = archive.GetEntry("manifest.sig")
            ?? throw new InvalidDataException("Pakette manifest.sig bulunamadı.");

        var manifestBytes = await ReadAllBytesAsync(manifestEntry, cancellationToken);
        var signature = await ReadAllBytesAsync(signatureEntry, cancellationToken);

        // Anahtar, manifestin HENÜZ DOĞRULANMAMIŞ kimliğinden seçilir. Bu güvenli, çünkü seçim
        // bir güven kararı değil: kimliği değiştiren saldırgan ya kutuda bulunmayan bir anahtara
        // işaret eder (ret), ya da bulunan anahtarla imzası tutmaz (ret). Alternatif - tek sabit
        // anahtarla doğrulayıp kimliği hiç okumamak - manifestteki alanı süs hâline getirirdi.
        var signingKeyId = ReadSigningKeyId(manifestBytes);
        using var rsa = _keyStore.Load(signingKeyId);
        if (!rsa.VerifyData(
                manifestBytes,
                signature,
                HashAlgorithmName.SHA256,
                RSASignaturePadding.Pss))
        {
            throw new CryptographicException(
                $"Paket manifest imzası geçersiz ({signingKeyId} anahtarıyla doğrulanamadı).");
        }

        var manifest = JsonSerializer.Deserialize<BranchBoxPackageManifest>(manifestBytes, JsonOptions)
            ?? throw new InvalidDataException("Paket manifesti okunamadı.");
        manifest.Validate();

        // İmzayı doğrulayan anahtar ile manifestin nihai olarak okunan kimliği aynı olmalı: ön
        // okuma ile deserialize'ın farklı değer görmesi (ör. mükerrer JSON alanı) doğrulanan
        // paketle uygulanan paketi ayırırdı.
        if (!string.Equals(manifest.SigningKeyId, signingKeyId, StringComparison.Ordinal))
        {
            throw new CryptographicException("Manifestteki imzalama anahtarı kimliği tutarsız.");
        }

        var payloadHash = await PackagePayloadHasher.ComputeArchiveAsync(archive.Entries, cancellationToken);
        if (!string.Equals(payloadHash, manifest.PayloadSha256, StringComparison.OrdinalIgnoreCase))
        {
            throw new CryptographicException("Paket payload hash'i manifestle eşleşmiyor.");
        }

        return new VerifiedBranchBoxManifest(manifest, manifestBytes);
    }

    /// <summary>
    /// İmzalama kimliğini manifestten okur. Manifestin tamamı burada modele bağlanmaz: bu noktada
    /// elimizdeki byte'lar doğrulanmamış ve tek ihtiyacımız hangi anahtarın deneneceği.
    /// </summary>
    private static string ReadSigningKeyId(byte[] manifestBytes)
    {
        try
        {
            using var document = JsonDocument.Parse(manifestBytes);
            if (!document.RootElement.TryGetProperty("signingKeyId", out var keyId) ||
                keyId.ValueKind != JsonValueKind.String)
            {
                throw new InvalidDataException("Manifest imzalama anahtarı kimliği (signingKeyId) içermiyor.");
            }

            return keyId.GetString()!;
        }
        catch (JsonException exception)
        {
            throw new InvalidDataException("Paket manifesti geçerli bir JSON değil.", exception);
        }
    }

    private static void ValidateEntryPaths(IEnumerable<ZipArchiveEntry> entries)
    {
        foreach (var entry in entries)
        {
            var path = PackagePayloadHasher.Normalize(entry.FullName);
            if (path.StartsWith('/') ||
                Path.IsPathRooted(path) ||
                path.Split('/', StringSplitOptions.RemoveEmptyEntries).Contains("..", StringComparer.Ordinal))
            {
                throw new InvalidDataException($"Paket güvenli olmayan bir yol içeriyor: {entry.FullName}.");
            }
        }
    }

    private static async Task<byte[]> ReadAllBytesAsync(
        ZipArchiveEntry entry,
        CancellationToken cancellationToken)
    {
        await using var input = entry.Open();
        await using var output = new MemoryStream();
        await input.CopyToAsync(output, cancellationToken);
        return output.ToArray();
    }
}
