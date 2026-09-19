namespace Restaurant.Devices;

/// <summary>
/// bkz. REST-281 - cihaz kuyruğu ve şube kutusu kayıt defterinin hata kodları.
/// Ön ek <c>Devices:</c>; <see cref="DevicesDomainSharedModule"/> bu ad alanını
/// <see cref="Localization.DevicesResource"/>'a bağlar.
/// </summary>
public static class DevicesErrorCodes
{
    /* ========================================
     * CİHAZ KOMUT KUYRUĞU
     * ======================================== */

    public const string DeviceCommandNotClaimable = "Devices:DeviceCommand:NotClaimable";
    public const string DeviceCommandAlreadyCompleted = "Devices:DeviceCommand:AlreadyCompleted";
    public const string DeviceCommandNotResolvable = "Devices:DeviceCommand:NotResolvable";
    public const string DeviceCommandLeaseLost = "Devices:DeviceCommand:LeaseLost";
    public const string DeviceCommandNotRenewable = "Devices:DeviceCommand:NotRenewable";
    public const string DeviceCommandNotReleasable = "Devices:DeviceCommand:NotReleasable";

    /* ========================================
     * KUTU İÇİ ÇALIŞMA ZAMANI (bkz. REST-310)
     * ======================================== */

    /// <summary>Komutun hedeflediği cihaz kutunun kayıtlarında yok.</summary>
    public const string DeviceNotFound = "Devices:Device:NotFound";

    /// <summary>Cihazın DriverKey'i için kayıtlı adaptör yok; komut düşürülmez, dead-letter'a alınır.</summary>
    public const string DeviceAdapterNotFound = "Devices:Device:AdapterNotFound";

    /// <summary>Komutun gövdesi türünün beklediği şekle çözülemedi.</summary>
    public const string DeviceCommandPayloadInvalid = "Devices:DeviceCommand:PayloadInvalid";

    /* ========================================
     * ŞUBE KUTUSU KAYIT DEFTERİ
     * ======================================== */

    public const string BranchBoxNotActive = "Devices:BranchBox:NotActive";
    public const string BranchBoxRevoked = "Devices:BranchBox:Revoked";

    /// <summary>
    /// bkz. REST-319 - kutu buluta bağlanabilir durumda değil (henüz provizyonlanmamış veya
    /// iptal edilmiş). <see cref="BranchBoxNotActive"/>'den AYRI: o "yazma otoritesi kutuda
    /// değil" der, bu "kimlik geçerli değil" der.
    /// </summary>
    public const string BranchBoxNotConnectable = "Devices:BranchBox:NotConnectable";

    /// <summary>bkz. REST-319 - istenen durum geçişi yaşam döngüsünde geçerli değil.</summary>
    public const string BranchBoxInvalidStateTransition = "Devices:BranchBox:InvalidStateTransition";

    /// <summary>
    /// bkz. REST-319 - aktivasyon istendi ama kutu <c>Ready</c> değil; başlangıç paketi
    /// uygulanıp doğrulanmadan şubenin yazma otoritesi devredilmez.
    /// </summary>
    public const string BranchBoxNotReadyForActivation = "Devices:BranchBox:NotReadyForActivation";

    /// <summary>
    /// bkz. REST-321 - aktif kutu normal iptal yoluyla kapatılamaz; acil iptal ayrı izin ve
    /// kurtarma prosedürü ister.
    /// </summary>
    public const string BranchBoxActiveRequiresEmergencyRevoke = "Devices:BranchBox:ActiveRequiresEmergencyRevoke";

    /// <summary>bkz. REST-321 - iptal/geçiş iptali gerekçesizdir; gerekçe zorunludur.</summary>
    public const string BranchBoxReasonRequired = "Devices:BranchBox:ReasonRequired";

    /// <summary>bkz. REST-321 - şubede iptal edilecek hazırlanmış bir geçiş yok.</summary>
    public const string BranchBoxNoCutoverInProgress = "Devices:BranchBox:NoCutoverInProgress";
    public const string BranchBoxAlreadyExistsForBranch = "Devices:BranchBox:AlreadyExistsForBranch";
    public const string EnrollmentTokenAlreadyUsed = "Devices:EnrollmentToken:AlreadyUsed";
    public const string EnrollmentTokenExpired = "Devices:EnrollmentToken:Expired";
    public const string EnrollmentTokenInvalid = "Devices:EnrollmentToken:Invalid";
    public const string TerminalInvalid = "Devices:Terminal:Invalid";

    /* ========================================
     * YAZILIM ROLLOUT'U (bkz. REST-331)
     * ======================================== */

    /// <summary>Aynı sürüm ikinci kez kaydedilemez; sürüm kutuda release klasörünün adıdır.</summary>
    public const string RolloutReleaseVersionExists = "Devices:Rollout:ReleaseVersionExists";

    /// <summary>Geri çekilmiş sürüm yeni plana ya da kutuya atanamaz.</summary>
    public const string RolloutReleaseWithdrawn = "Devices:Rollout:ReleaseWithdrawn";

    /// <summary>İmza, hash ya da manifest doğrulaması başarısız; ayrıntı yalnız sunucu günlüğündedir.</summary>
    public const string RolloutInvalidPackage = "Devices:Rollout:InvalidPackage";

    public const string RolloutPackageTooLarge = "Devices:Rollout:PackageTooLarge";

    /// <summary>Bulutta paket doğrulama anahtarı dizini yapılandırılmamış.</summary>
    public const string RolloutSigningKeysNotConfigured = "Devices:Rollout:SigningKeysNotConfigured";

    public const string RolloutInvalidTransition = "Devices:Rollout:InvalidTransition";

    /// <summary>Kapsamı çakışan, sonuçlanmamış başka bir plan var.</summary>
    public const string RolloutOverlappingPlan = "Devices:Rollout:OverlappingPlan";

    public const string RolloutInvalidThreshold = "Devices:Rollout:InvalidThreshold";

    /// <summary>Kutunun bildirdiği sürüm bu pakete yükseltilemez (aralık dışı ya da eski sürüme düşüş).</summary>
    public const string RolloutIncompatibleBox = "Devices:Rollout:IncompatibleBox";

    public const string RolloutReasonRequired = "Devices:Rollout:ReasonRequired";

    /// <summary>
    /// bkz. REST-331 Faz 5 (kabul kriteri 8) - kutunun yazılım kanalı yeteneği yok (REST-331 öncesi
    /// sürüm): hedef atansa bile çekip kuramaz. Bu kutu elle kurulmalıdır.
    /// </summary>
    public const string RolloutBoxCannotSelfUpdate = "Devices:Rollout:BoxCannotSelfUpdate";

    /// <summary>Sürüm asgari güvenli sürümün altında; plana ya da kutuya atanamaz.</summary>
    public const string RolloutBelowMinimumVersion = "Devices:Rollout:BelowMinimumVersion";

    /* ========================================
     * LAN SERTİFİKASI (bkz. REST-331 Faz 4)
     * ======================================== */

    /// <summary>Talep bekleyen ya da kirası dolmuş durumda değil; başka bir worker almış olabilir.</summary>
    public const string CertificateRequestNotDue = "Devices:Certificate:RequestNotDue";

    /// <summary>Verilen sertifikanın anahtarı kutunun CSR'ıyla tutmuyor.</summary>
    public const string CertificateKeyMismatch = "Devices:Certificate:KeyMismatch";
}
