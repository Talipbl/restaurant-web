using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Restaurant.Devices.Packaging;
using System;
using System.IO;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using Volo.Abp;
using Volo.Abp.BlobStoring;
using Volo.Abp.DependencyInjection;

namespace Restaurant.Devices.Rollout
{
    /// <summary>Release paketlerinin blob kabı. Host'a aittir, kiracı yolu yoktur.</summary>
    [BlobContainerName("branch-box-releases")]
    public class BranchBoxReleaseContainer
    {
    }

    public class BranchBoxReleaseOptions
    {
        public const string SectionName = "BranchBox:Releases";

        /// <summary>
        /// Paket imzasını doğrulayan PUBLIC anahtarların dizini (<c>&lt;keyId&gt;.pem</c>); kutudaki
        /// <c>config/update-keys</c> ile aynı içerik. Özel anahtar buluta hiç gelmez: bulut paketi
        /// imzalamaz, yalnız release hattının imzasını doğrular.
        /// </summary>
        public string? SigningKeysPath { get; set; }
    }

    /// <summary>
    /// Yüklenen paketi okur ve updater'la AYNI doğrulayıcıdan geçirir
    /// (<see cref="BranchBoxPackageVerifier"/>, <c>Restaurant.Device.Packaging</c>).
    ///
    /// <para>
    /// Doğrulama hatasının ayrıntısı yalnız sunucu günlüğüne yazılır; istemciye tek bir kod döner.
    /// Ayrıntılı hata ("şu anahtarla doğrulanamadı", "hash şu değil") imza denemesi yapan birine
    /// geri bildirim olurdu.
    /// </para>
    /// </summary>
    public class BranchBoxReleasePackageReader : ITransientDependency
    {
        private readonly BranchBoxReleaseOptions _options;
        private readonly ILogger<BranchBoxReleasePackageReader> _logger;

        public BranchBoxReleasePackageReader(
            IOptions<BranchBoxReleaseOptions> options,
            ILogger<BranchBoxReleasePackageReader> logger)
        {
            _options = options.Value;
            _logger = logger;
        }

        /// <summary>
        /// Akışı sınırlı belleğe okur, özetini çıkarır ve doğrular. Sınır aşılırsa okuma yarıda
        /// kesilir: 512 MiB üzerini belleğe almak sunucuyu tek istekle yorabilirdi.
        /// </summary>
        public virtual async Task<BranchBoxReleasePackage> ReadAsync(Stream source, CancellationToken cancellationToken = default)
        {
            EnsureSigningKeysConfigured();

            return await ReadAsync(await ReadBoundedAsync(source, cancellationToken), cancellationToken);
        }

        /// <summary>Belleğe alınmış sürüm zipini doğrular (genel kurulum paketinin içinden çıkarılan zip).</summary>
        public virtual async Task<BranchBoxReleasePackage> ReadAsync(byte[] bytes, CancellationToken cancellationToken = default)
        {
            EnsureSigningKeysConfigured();

            var packageSha256 = Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();

            try
            {
                var verifier = new BranchBoxPackageVerifier(new DirectorySigningKeyStore(_options.SigningKeysPath));
                using var stream = new MemoryStream(bytes, writable: false);
                var verified = await ((IBranchBoxPackageStreamVerifier)verifier).VerifyAsync(stream, cancellationToken);

                return new BranchBoxReleasePackage(bytes, packageSha256, verified.Manifest, verified.ManifestBytes);
            }
            catch (Exception exception) when (exception is CryptographicException or InvalidDataException
                                                  or System.Text.Json.JsonException)
            {
                _logger.LogWarning(exception, "BranchBox paketi doğrulanamadı (sha256={PackageSha256}).", packageSha256);
                throw new BusinessException(DevicesErrorCodes.RolloutInvalidPackage);
            }
        }

        private void EnsureSigningKeysConfigured()
        {
            if (string.IsNullOrWhiteSpace(_options.SigningKeysPath))
            {
                throw new BusinessException(DevicesErrorCodes.RolloutSigningKeysNotConfigured);
            }
        }

        internal static async Task<byte[]> ReadBoundedAsync(Stream source, CancellationToken cancellationToken)
        {
            using var buffer = new MemoryStream();
            var chunk = new byte[81920];
            int read;
            while ((read = await source.ReadAsync(chunk, cancellationToken)) > 0)
            {
                if (buffer.Length + read > BranchBoxRolloutConsts.MaxPackageBytes)
                {
                    throw new BusinessException(DevicesErrorCodes.RolloutPackageTooLarge)
                        .WithData("MaxBytes", BranchBoxRolloutConsts.MaxPackageBytes);
                }

                buffer.Write(chunk, 0, read);
            }

            return buffer.ToArray();
        }
    }

    public sealed record BranchBoxReleasePackage(
        byte[] Content,
        string PackageSha256,
        BranchBoxPackageManifest Manifest,
        byte[] ManifestBytes);
}
