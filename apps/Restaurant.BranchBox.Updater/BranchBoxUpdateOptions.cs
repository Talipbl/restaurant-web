using System.Runtime.InteropServices;

namespace Restaurant.BranchBox.Updater;

public sealed class BranchBoxUpdateOptions
{
    public required string RootPath { get; init; }

    /// <summary>Kutunun kabul ettiği imzalama anahtarlarının dizini; dosya adı = manifestteki keyId.</summary>
    public required string SigningKeysPath { get; init; }

    public required string ConnectionString { get; init; }

    public string ServiceName { get; init; } = "Restaurant BranchBox";

    public Uri HealthUri { get; init; } = new("https://127.0.0.1:8443/health");

    public TimeSpan OperationTimeout { get; init; } = TimeSpan.FromMinutes(2);

    public string RuntimeIdentifier { get; init; } = RuntimeInformation.RuntimeIdentifier;

    public string ReleasesPath => Path.Combine(RootPath, "releases");

    public string StatePath => Path.Combine(RootPath, "state", "update-state.json");

    public string MaintenancePath => Path.Combine(RootPath, "state", "update-maintenance.json");

    public string ActiveReleasePath => Path.Combine(RootPath, "active-release.json");

    public string BackupsPath => Path.Combine(RootPath, "backups");

    public string ConfigPath => Path.Combine(RootPath, "config", "appsettings.json");

    public void Validate(bool requireSigningKeys = true)
    {
        if (string.IsNullOrWhiteSpace(RootPath) || !Path.IsPathFullyQualified(RootPath))
        {
            throw new InvalidOperationException("RootPath mutlak bir yol olmalıdır.");
        }

        if (requireSigningKeys)
        {
            new Restaurant.Devices.Packaging.DirectorySigningKeyStore(SigningKeysPath).EnsureAnyKeyExists();
        }

        if (string.IsNullOrWhiteSpace(ConnectionString))
        {
            throw new InvalidOperationException("BranchBox veritabanı bağlantı dizesi zorunludur.");
        }

        if (!HealthUri.IsAbsoluteUri ||
            (HealthUri.Scheme != Uri.UriSchemeHttp && HealthUri.Scheme != Uri.UriSchemeHttps))
        {
            throw new InvalidOperationException("HealthUri mutlak bir HTTP/HTTPS adresi olmalıdır.");
        }

        Directory.CreateDirectory(ReleasesPath);
        Directory.CreateDirectory(BackupsPath);
        Directory.CreateDirectory(Path.GetDirectoryName(StatePath)!);
        Directory.CreateDirectory(Path.GetDirectoryName(ConfigPath)!);
    }
}
