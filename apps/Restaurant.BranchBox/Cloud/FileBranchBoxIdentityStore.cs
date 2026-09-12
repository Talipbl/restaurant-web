using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.AspNetCore.DataProtection;
using Restaurant.Devices.Identity;

namespace Restaurant.BranchBox.Cloud;

/// <summary>Credential'ı şifreli, kimlik durumunu atomik bir dosyada tutar.</summary>
public sealed class FileBranchBoxIdentityStore : IBranchBoxIdentityStore
{
    private const string ProtectorPurpose = "Restaurant.BranchBox.Identity.v1";
    private readonly BranchBoxPaths _paths;
    private readonly IDataProtector _protector;
    private readonly SemaphoreSlim _gate = new(1, 1);

    public FileBranchBoxIdentityStore(BranchBoxPaths paths, IDataProtectionProvider dataProtectionProvider)
    {
        _paths = paths;
        _protector = dataProtectionProvider.CreateProtector(ProtectorPurpose);
    }

    public async Task<BranchBoxIdentity?> ReadAsync(CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken);
        try
        {
            return await ReadCoreAsync(cancellationToken);
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task SaveAsync(BranchBoxIdentity identity, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(identity);
        Validate(identity);

        await _gate.WaitAsync(cancellationToken);
        try
        {
            await SaveCoreAsync(identity, cancellationToken);
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task MarkRevokedAsync(DateTime revokedAt, CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken);
        try
        {
            var identity = await ReadCoreAsync(cancellationToken);
            if (identity == null || identity.IsRevoked)
            {
                return;
            }

            await SaveCoreAsync(new BranchBoxIdentity
            {
                FormatVersion = identity.FormatVersion,
                BoxId = identity.BoxId,
                TenantId = identity.TenantId,
                OrganizationUnitId = identity.OrganizationUnitId,
                Credential = identity.Credential,
                ProvisionedAt = identity.ProvisionedAt,
                RevokedAt = revokedAt
            }, cancellationToken);
        }
        finally
        {
            _gate.Release();
        }
    }

    private async Task<BranchBoxIdentity?> ReadCoreAsync(CancellationToken cancellationToken)
    {
        if (!File.Exists(_paths.IdentityPath))
        {
            return null;
        }

        try
        {
            await using var stream = new FileStream(
                _paths.IdentityPath,
                FileMode.Open,
                FileAccess.Read,
                FileShare.Read,
                4096,
                FileOptions.Asynchronous | FileOptions.SequentialScan);
            var persisted = await JsonSerializer.DeserializeAsync<PersistedIdentity>(
                stream,
                cancellationToken: cancellationToken);

            if (persisted == null || persisted.FormatVersion != BranchBoxIdentity.CurrentFormatVersion)
            {
                throw new InvalidDataException("BranchBox kimlik dosyasının biçim sürümü desteklenmiyor.");
            }

            var identity = new BranchBoxIdentity
            {
                FormatVersion = persisted.FormatVersion,
                BoxId = persisted.BoxId,
                TenantId = persisted.TenantId,
                OrganizationUnitId = persisted.OrganizationUnitId,
                Credential = _protector.Unprotect(persisted.ProtectedCredential),
                ProvisionedAt = persisted.ProvisionedAt,
                RevokedAt = persisted.RevokedAt,
                ActivationPending = persisted.ActivationPending
            };
            Validate(identity);
            return identity;
        }
        catch (Exception exception) when (exception is IOException or JsonException or CryptographicException or InvalidDataException)
        {
            throw new BranchBoxIdentityException(
                "BranchBox kimlik dosyası okunamadı; yeniden provizyon için operatör müdahalesi gerekiyor.",
                exception);
        }
    }

    private async Task SaveCoreAsync(BranchBoxIdentity identity, CancellationToken cancellationToken)
    {
        Directory.CreateDirectory(_paths.IdentityDirectory);
        var temporaryPath = _paths.IdentityPath + "." + Guid.NewGuid().ToString("N") + ".tmp";
        var persisted = new PersistedIdentity
        {
            FormatVersion = identity.FormatVersion,
            BoxId = identity.BoxId,
            TenantId = identity.TenantId,
            OrganizationUnitId = identity.OrganizationUnitId,
            ProtectedCredential = _protector.Protect(identity.Credential),
            ProvisionedAt = identity.ProvisionedAt,
            RevokedAt = identity.RevokedAt,
            ActivationPending = identity.ActivationPending
        };

        try
        {
            await using (var stream = new FileStream(
                temporaryPath,
                FileMode.CreateNew,
                FileAccess.Write,
                FileShare.None,
                4096,
                FileOptions.Asynchronous | FileOptions.WriteThrough))
            {
                await JsonSerializer.SerializeAsync(stream, persisted, cancellationToken: cancellationToken);
                await stream.FlushAsync(cancellationToken);
            }

            if (File.Exists(_paths.IdentityPath))
            {
                File.Replace(temporaryPath, _paths.IdentityPath, destinationBackupFileName: null);
            }
            else
            {
                File.Move(temporaryPath, _paths.IdentityPath);
            }
        }
        finally
        {
            if (File.Exists(temporaryPath))
            {
                File.Delete(temporaryPath);
            }
        }
    }

    private static void Validate(BranchBoxIdentity identity)
    {
        if (identity.FormatVersion != BranchBoxIdentity.CurrentFormatVersion
            || identity.BoxId == Guid.Empty
            || identity.TenantId == Guid.Empty
            || identity.OrganizationUnitId == Guid.Empty
            || string.IsNullOrWhiteSpace(identity.Credential))
        {
            throw new InvalidDataException("BranchBox kimliği zorunlu alanları içermiyor.");
        }
    }

    private sealed class PersistedIdentity
    {
        public int FormatVersion { get; init; }
        public Guid BoxId { get; init; }
        public Guid TenantId { get; init; }
        public Guid OrganizationUnitId { get; init; }
        public string ProtectedCredential { get; init; } = string.Empty;
        public DateTime ProvisionedAt { get; init; }
        public DateTime? RevokedAt { get; init; }

        /// <summary>
        /// bkz. REST-320 - kutunun yazma otoritesini BEKLEDİĞİ bilgisi. Alan dosyada tutulmazsa
        /// her okuma <c>false</c> döner: kurulum ekranı hiç açılmaz (satış ekranı aktarım
        /// bitmeden gelir) ve <c>BootstrapOrchestrator</c> aktarımı hiç başlatmaz. Eski
        /// dosyalarda alan yoktur ve <c>false</c> okunur — aktif kutular için doğru değer;
        /// bekleyen kutu ilk heartbeat cevabıyla kendini düzeltir.
        /// </summary>
        public bool ActivationPending { get; init; }
    }
}
