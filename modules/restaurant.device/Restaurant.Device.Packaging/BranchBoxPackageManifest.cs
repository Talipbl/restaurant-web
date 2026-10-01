using System.Text.Json.Serialization;

namespace Restaurant.Devices.Packaging;

public sealed class BranchBoxPackageManifest
{
    public int ManifestVersion { get; set; } = 1;

    public required string PackageId { get; set; }

    public required string Version { get; set; }

    public required string RuntimeIdentifier { get; set; }

    public string? MinimumCurrentVersion { get; set; }

    public string? MaximumCurrentVersion { get; set; }

    public required string TargetSchemaVersion { get; set; }

    public List<string> RollbackSchemaVersions { get; set; } = [];

    public required string PayloadSha256 { get; set; }

    public required DateTimeOffset PublishedAtUtc { get; set; }

    public required string SigningKeyId { get; set; }

    public string? MinimumSyncProtocolVersion { get; set; }

    [JsonIgnore]
    public Version ParsedVersion => ParseVersion(Version, nameof(Version));

    public void Validate()
    {
        if (ManifestVersion != 1)
        {
            throw new InvalidDataException($"Desteklenmeyen manifest sürümü: {ManifestVersion}.");
        }

        Require(PackageId, nameof(PackageId));
        Require(RuntimeIdentifier, nameof(RuntimeIdentifier));
        Require(TargetSchemaVersion, nameof(TargetSchemaVersion));
        Require(SigningKeyId, nameof(SigningKeyId));

        _ = ParsedVersion;
        if (PayloadSha256.Length != 64 || !PayloadSha256.All(Uri.IsHexDigit))
        {
            throw new InvalidDataException("PayloadSha256 geçerli bir SHA-256 hex değeri değil.");
        }

        if (MinimumCurrentVersion is not null)
        {
            _ = ParseVersion(MinimumCurrentVersion, nameof(MinimumCurrentVersion));
        }

        if (MaximumCurrentVersion is not null)
        {
            _ = ParseVersion(MaximumCurrentVersion, nameof(MaximumCurrentVersion));
        }
    }

    public void EnsureCanUpgradeFrom(string? currentVersion)
    {
        if (string.IsNullOrWhiteSpace(currentVersion))
        {
            return;
        }

        var current = ParseVersion(currentVersion, nameof(currentVersion));
        if (MinimumCurrentVersion is not null && current < ParseVersion(MinimumCurrentVersion, nameof(MinimumCurrentVersion)))
        {
            throw new InvalidOperationException(
                $"Mevcut sürüm ({currentVersion}) paketin desteklediği en düşük sürümden ({MinimumCurrentVersion}) eski.");
        }

        if (MaximumCurrentVersion is not null && current > ParseVersion(MaximumCurrentVersion, nameof(MaximumCurrentVersion)))
        {
            throw new InvalidOperationException(
                $"Mevcut sürüm ({currentVersion}) paketin desteklediği en yüksek sürümden ({MaximumCurrentVersion}) yeni.");
        }

        if (ParsedVersion <= current)
        {
            throw new InvalidOperationException(
                $"Downgrade veya aynı sürüm kurulumu reddedildi: {currentVersion} → {Version}.");
        }
    }

    private static Version ParseVersion(string value, string field)
    {
        if (!System.Version.TryParse(value, out var version))
        {
            throw new InvalidDataException($"{field} geçerli bir sürüm değil: {value}.");
        }

        return version;
    }

    private static void Require(string value, string field)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            throw new InvalidDataException($"Manifest alanı boş bırakılamaz: {field}.");
        }
    }
}

public sealed record VerifiedBranchBoxPackage(
    string PackagePath,
    BranchBoxPackageManifest Manifest,
    byte[] ManifestBytes);

/// <summary>bkz. REST-331 - dosya yolu olmadan (bulutta, akıştan) doğrulanmış manifest.</summary>
public sealed record VerifiedBranchBoxManifest(
    BranchBoxPackageManifest Manifest,
    byte[] ManifestBytes);
