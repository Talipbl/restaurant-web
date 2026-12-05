using Restaurant.Devices.Rollout;
using System;
using Volo.Abp;
using Volo.Abp.Domain.Entities.Auditing;

namespace Restaurant.Devices.Entities
{
    /// <summary>
    /// Filoya dağıtılabilir bir BranchBox sürümü.
    ///
    /// <para>
    /// <b>Host'a aittir</b> (kiracısızdır): sürüm bütün filonun ortak yazılımıdır. Kayıt yalnız
    /// imzası ve payload hash'i bulutta DOĞRULANMIŞ paketten açılır; alanlar o manifestten
    /// kopyalanır, elle girilmez. Kutu da paketi indirince yeniden doğrular — bulutun doğrulaması
    /// kutununkinin yerine geçmez, yanlış paketin filoya atanmasını baştan engeller.
    /// </para>
    ///
    /// <para>
    /// İmza, <see cref="ManifestJson"/>'un HAM baytları üzerindedir; bu yüzden metin yeniden
    /// serileştirilmeden saklanır.
    /// </para>
    /// </summary>
    public class BranchBoxRelease : FullAuditedAggregateRoot<Guid>
    {
        public string Version { get; private set; } = null!;

        public string PackageId { get; private set; } = null!;

        public string RuntimeIdentifier { get; private set; } = null!;

        public string? MinimumCurrentVersion { get; private set; }

        public string? MaximumCurrentVersion { get; private set; }

        public string TargetSchemaVersion { get; private set; } = null!;

        public string PayloadSha256 { get; private set; } = null!;

        /// <summary>ZIP dosyasının tamamının özeti; kutu indirmenin bütünlüğünü buna karşı sınar.</summary>
        public string PackageSha256 { get; private set; } = null!;

        public long PackageSizeBytes { get; private set; }

        public string SigningKeyId { get; private set; } = null!;

        public DateTime PublishedAt { get; private set; }

        public string? MinimumSyncProtocolVersion { get; private set; }

        public string ManifestJson { get; private set; } = null!;

        public string BlobName { get; private set; } = null!;

        /// <summary>
        /// Genel kurulum paketinin blob adı; yalnız sürüm zipi yüklenmişse boştur ve sürüm kutu
        /// kurulumunda seçilemez.
        /// </summary>
        public string? InstallerBlobName { get; private set; }

        public BranchBoxReleaseStatus Status { get; private set; }

        /// <summary>
        /// Güvenlik açısından zorunlu sürüm: bu sürümü hedefleyen kutu bakım penceresini
        /// BEKLEMEZ (açık kasa kontrolü yine delinmez). Bayrak manifestte değil bulutta tutulur:
        /// bir sürümün zorunlu hâle gelmesi çoğu zaman yayından SONRA anlaşılır.
        /// </summary>
        public bool IsSecurityRequired { get; private set; }

        public string? Notes { get; private set; }

        protected BranchBoxRelease()
        {
        }

        public BranchBoxRelease(
            Guid id,
            string version,
            string packageId,
            string runtimeIdentifier,
            string? minimumCurrentVersion,
            string? maximumCurrentVersion,
            string targetSchemaVersion,
            string payloadSha256,
            string packageSha256,
            long packageSizeBytes,
            string signingKeyId,
            DateTime publishedAt,
            string? minimumSyncProtocolVersion,
            string manifestJson,
            string blobName,
            bool isSecurityRequired,
            string? notes) : base(id)
        {
            Version = Check.NotNullOrWhiteSpace(version, nameof(version), BranchBoxRolloutConsts.MaxVersionLength);
            ParseVersion(version);
            PackageId = Check.NotNullOrWhiteSpace(packageId, nameof(packageId), BranchBoxRolloutConsts.MaxPackageIdLength);
            RuntimeIdentifier = Check.NotNullOrWhiteSpace(
                runtimeIdentifier, nameof(runtimeIdentifier), BranchBoxRolloutConsts.MaxRuntimeIdentifierLength);
            MinimumCurrentVersion = minimumCurrentVersion;
            MaximumCurrentVersion = maximumCurrentVersion;
            TargetSchemaVersion = Check.NotNullOrWhiteSpace(
                targetSchemaVersion, nameof(targetSchemaVersion), BranchBoxRolloutConsts.MaxSchemaVersionLength);
            PayloadSha256 = Check.NotNullOrWhiteSpace(payloadSha256, nameof(payloadSha256), 64);
            PackageSha256 = Check.NotNullOrWhiteSpace(packageSha256, nameof(packageSha256), 64);
            PackageSizeBytes = packageSizeBytes;
            SigningKeyId = Check.NotNullOrWhiteSpace(
                signingKeyId, nameof(signingKeyId), BranchBoxRolloutConsts.MaxSigningKeyIdLength);
            PublishedAt = publishedAt;
            MinimumSyncProtocolVersion = minimumSyncProtocolVersion;
            ManifestJson = Check.NotNullOrWhiteSpace(
                manifestJson, nameof(manifestJson), BranchBoxRolloutConsts.MaxManifestLength);
            BlobName = Check.NotNullOrWhiteSpace(blobName, nameof(blobName), BranchBoxRolloutConsts.MaxBlobNameLength);
            Status = BranchBoxReleaseStatus.Available;
            IsSecurityRequired = isSecurityRequired;
            Notes = Check.Length(notes, nameof(notes), BranchBoxRolloutConsts.MaxNotesLength);
        }

        public void AttachInstaller(string blobName)
        {
            InstallerBlobName = Check.NotNullOrWhiteSpace(blobName, nameof(blobName), BranchBoxRolloutConsts.MaxBlobNameLength);
        }

        /// <summary>Kutu kurulum paketine sunulabilir mi: geri çekilmemiş ve kurulum paketi var.</summary>
        public bool IsInstallable => Status == BranchBoxReleaseStatus.Available && InstallerBlobName != null;

        public void Withdraw()
        {
            Status = BranchBoxReleaseStatus.Withdrawn;
        }

        public void SetSecurityRequired(bool isSecurityRequired)
        {
            IsSecurityRequired = isSecurityRequired;
        }

        public void EnsureAssignable()
        {
            if (Status != BranchBoxReleaseStatus.Available)
            {
                throw new BusinessException(DevicesErrorCodes.RolloutReleaseWithdrawn)
                    .WithData("Version", Version);
            }
        }

        /// <summary>
        /// Kutunun bildirdiği sürümden bu pakete yükseltilebilir mi. Updater'ın kuralıyla aynıdır
        /// (<c>BranchBoxPackageManifest.EnsureCanUpgradeFrom</c>): aralık dışı sürüm ve eski/aynı
        /// sürüme "yükseltme" reddedilir. Tek fark: sürümü BİLİNMEYEN kutu burada uyumsuz sayılır —
        /// updater ilk kurulumda sürümsüz başlayabilir, ama bulut hiç heartbeat atmamış kutuya
        /// hedef atamamalıdır.
        /// </summary>
        public bool CanUpgradeFrom(string? currentVersion)
        {
            if (!System.Version.TryParse(currentVersion, out var current))
            {
                return false;
            }

            if (MinimumCurrentVersion != null && current < ParseVersion(MinimumCurrentVersion))
            {
                return false;
            }

            if (MaximumCurrentVersion != null && current > ParseVersion(MaximumCurrentVersion))
            {
                return false;
            }

            return ParseVersion(Version) > current;
        }

        /// <summary>Bu sürüm verilenden YENİ mi; verilen sürüm çözümlenemiyorsa false.</summary>
        public bool IsNewerThan(string? otherVersion) =>
            System.Version.TryParse(otherVersion, out var other) && ParseVersion(Version) > other;

        /// <summary>Verilen sürüm bu sürümün ALTINDA mı; sürümü bilinmeyen kutu da altında sayılır.</summary>
        public bool IsAbove(string? currentVersion) =>
            !System.Version.TryParse(currentVersion, out var current) || current < ParseVersion(Version);

        public bool IsSameVersion(string? currentVersion) =>
            System.Version.TryParse(currentVersion, out var current) && current == ParseVersion(Version);

        private static Version ParseVersion(string value) =>
            System.Version.TryParse(value, out var parsed)
                ? parsed
                : throw new ArgumentException($"Geçerli bir sürüm değil: {value}.");
    }
}
