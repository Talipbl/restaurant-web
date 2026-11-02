namespace Restaurant.Devices.Rollout
{
    /// <summary>
    /// Kutunun kademeli dağıtım halkası. Sıra önemlidir: plan halkaları
    /// küçükten büyüğe açar. Yeni kutu <see cref="General"/> doğar; host kutuyu erken halkaya
    /// bilinçli olarak alır (pilot/test şubeleri).
    /// </summary>
    public enum BranchBoxRing
    {
        Canary = 1,
        Early = 2,
        General = 3
    }

    public enum BranchBoxReleaseStatus
    {
        Available = 1,

        /// <summary>Yeni atama yapılamaz; mevcut atamalar kendiliğinden geri çekilmez (bkz. manager).</summary>
        Withdrawn = 2
    }

    /// <summary>
    /// Rollout planının yaşam döngüsü.
    /// <c>Halted</c> ile <c>Paused</c> ayrıdır: duraklatmayı host ister, durdurmayı başarısızlık
    /// eşiği tetikler ve host'un gerekçeyle devam ettirmesi gerekir.
    /// </summary>
    public enum BranchBoxRolloutStatus
    {
        Draft = 1,
        Running = 2,
        Paused = 3,
        Halted = 4,
        Completed = 5,
        Cancelled = 6
    }

    /// <summary>
    /// Kutunun rapor uçlarıyla bildirdiği güncelleme durumu.
    /// Değerler kalıcıdır ve tel üzerinde sayı olarak taşınır.
    /// </summary>
    public enum BranchBoxSoftwareUpdateState
    {
        Pending = 1,
        Downloading = 2,
        Validating = 3,
        Scheduled = 4,
        Applying = 5,
        Healthy = 6,
        RolledBack = 7,
        Failed = 8,

        /// <summary>Kutu hedefi uygulayamıyor ve kendiliğinden düzelmeyecek (uyumsuz sürüm, imza anahtarı yok…).</summary>
        Blocked = 9
    }

    public enum BranchBoxDesiredStateSource
    {
        /// <summary>Host hedefi doğrudan bu kutuya atadı; planlar bu kutuya dokunmaz.</summary>
        Direct = 1,

        Rollout = 2,

        /// <summary>
        /// Kutu asgari güvenli sürümün altında; bulut hedefi KENDİSİ atadı.
        /// Doğrudan atamayı ve planı geçersiz kılar (yalnız daha yeni bir sürüm onu geçebilir).
        /// </summary>
        Security = 3
    }

    public enum BranchBoxRolloutOperation
    {
        ReleaseRegistered = 1,
        ReleaseWithdrawn = 2,
        ReleaseSecurityFlagChanged = 3,
        PlanCreated = 10,
        PlanStarted = 11,
        PlanAdvanced = 12,
        PlanPaused = 13,
        PlanResumed = 14,
        PlanHalted = 15,
        PlanCancelled = 16,
        PlanCompleted = 17,
        DirectAssigned = 20,
        AssignmentCleared = 21,
        RingChanged = 22,

        /// <summary>Asgari güvenli sürümün altındaki kutuya otomatik hedef.</summary>
        SecurityAssigned = 23,

        /// <summary>Kutu bir hedefin SONUCUNU bildirdi (sağlıklı / geri alındı / başarısız / engellendi).</summary>
        BoxOutcomeReported = 30
    }

    /// <summary>
    /// Kutunun ve UpdateAgent'ın buluta bildirdiği hata KODLARI.
    /// Serbest metin buluta taşınmaz; ayrıntı kutunun günlüğündedir.
    /// </summary>
    public static class BranchBoxRolloutErrorCodes
    {
        public const string DownloadFailed = "Rollout:DownloadFailed";

        /// <summary>İnen ZIP'in özeti hedefteki özetle tutmuyor; paket silinir, yeniden indirilir.</summary>
        public const string PackageHashMismatch = "Rollout:PackageHashMismatch";

        /// <summary>İmza ya da payload hash'i geçersiz. Kendiliğinden düzelmez.</summary>
        public const string SignatureInvalid = "Rollout:SignatureInvalid";

        /// <summary>Paketi imzalayan anahtar kutuda yok (anahtar rotasyonu eksik). Kendiliğinden düzelmez.</summary>
        public const string SigningKeyMissing = "Rollout:SigningKeyMissing";

        /// <summary>Manifestteki sürüm hedefle tutmuyor.</summary>
        public const string VersionMismatch = "Rollout:VersionMismatch";

        /// <summary>Paket kutunun çalışan sürümünden yükseltme kabul etmiyor (aralık dışı / eski sürüm).</summary>
        public const string Incompatible = "Rollout:Incompatible";
    }

    public static class BranchBoxRolloutConsts
    {
        public const int MaxVersionLength = 32;

        public const int MaxRuntimeIdentifierLength = 32;

        public const int MaxSchemaVersionLength = 256;

        public const int MaxSigningKeyIdLength = 64;

        public const int MaxPackageIdLength = 128;

        /// <summary>İmzalı manifestin ham metni; imza bu baytlar üzerinde doğrulanır, yeniden serileştirilmez.</summary>
        public const int MaxManifestLength = 16 * 1024;

        public const int MaxNotesLength = 1024;

        public const int MaxReasonLength = 512;

        public const int MaxErrorCodeLength = 128;

        public const int MaxBlobNameLength = 256;

        /// <summary>Yüklenebilir paketin üst sınırı. Self-contained üç çıktı sıkıştırılmış hâlde bunun çok altındadır.</summary>
        public const long MaxPackageBytes = 512L * 1024 * 1024;

        /// <summary>Genel kurulum paketinin içerik listesi (<c>build-installer.ps1</c> yazar, kurulum doğrular).</summary>
        public const string InstallerContentsListEntry = "package-contents.sha256";

        /// <summary>Genel kurulum paketinde imzalı sürüm zipinin bulunduğu klasör.</summary>
        public const string InstallerReleaseFolder = "package/";

        public const int DefaultFailureThresholdPercent = 20;

        /// <summary>Kutunun hedef durum sözleşme sürümü.</summary>
        public const int DesiredStateProtocolVersion = 1;

        /// <summary>
        /// Kutuya teslim edilen hedef durumun geçerlilik süresi. Kutu süresi geçmiş bir hedefle
        /// kuruluma BAŞLAMAZ: günlerce çevrimdışı kalıp bakım penceresinde uyanan kutu, o arada
        /// geri çekilmiş bir sürümü kurmamalı. Önce hedefi tazeler.
        /// </summary>
        public static readonly System.TimeSpan DesiredStateValidity = System.TimeSpan.FromHours(24);

        /// <summary>Paket indirmede kutu kimlik sırrının taşındığı başlık (sır URL'ye konmaz).</summary>
        public const string CredentialHeaderName = "X-BranchBox-Credential";
    }
}
