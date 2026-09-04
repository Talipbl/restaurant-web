namespace Restaurant.Shared;

public static class SharedErrorCodes
{
    /* ========================================
     * ORGANIZATION UNIT
     * ======================================== */
    public const string HasChildren = "Shared:OrganizationUnit:HasChildren";
    public const string CurrentNotSelected = "Shared:OrganizationUnit:CurrentNotSelected";
    public const string CannotMoveToSelf = "Shared:OrganizationUnit:CannotMoveToSelf";
    public const string CannotMoveToDescendant = "Shared:OrganizationUnit:CannotMoveToDescendant";
    public const string UserAlreadyInOrganizationUnit = "Shared:OrganizationUnit:UserAlreadyInOrganizationUnit";

    /* ========================================
     * BRANCH OPERATION STATE
     * ======================================== */
    public const string BranchAlreadyFrozen = "Shared:BranchOperation:AlreadyFrozen";
    public const string BranchStockFrozen = "Shared:BranchOperation:StockFrozen";

    /// <summary>Dondurmayı koymayan bir akış çözmeye çalıştı.</summary>
    public const string BranchFreezeOwnerMismatch = "Shared:BranchOperation:FreezeOwnerMismatch";

    /* ========================================
     * BUSINESS DAY
     * ======================================== */
    public const string BusinessDayNotOpen = "Shared:BusinessDay:NotOpen";
    public const string BusinessDayAlreadyOpen = "Shared:BusinessDay:AlreadyOpen";
    public const string BusinessDayPreviousDayNotClosed = "Shared:BusinessDay:PreviousDayNotClosed";
    public const string BusinessDayHasOpenOrders = "Shared:BusinessDay:HasOpenOrders";
    public const string BusinessDayAlreadyClosed = "Shared:BusinessDay:AlreadyClosed";
    public const string BusinessDayInvalidStartHour = "Shared:BusinessDay:InvalidStartHour";

    /// <summary>Açık kasa oturumu varken gün sonu alınamaz.</summary>
    public const string BusinessDayHasOpenCashSessions = "Shared:BusinessDay:HasOpenCashSessions";

    /* ========================================
     * CASH SESSION
     * ======================================== */
    public const string CashSessionNotOpen = "Shared:CashSession:NotOpen";
    public const string CashSessionAlreadyOpen = "Shared:CashSession:AlreadyOpen";
    public const string CashSessionAlreadyClosed = "Shared:CashSession:AlreadyClosed";
    public const string CashMovementAmountMustBePositive = "Shared:CashSession:MovementAmountMustBePositive";
    public const string CashMovementDescriptionRequired = "Shared:CashSession:MovementDescriptionRequired";

    /* ========================================
     * DAY END REPORT
     * ======================================== */
    public const string DayEndReportNotFound = "Shared:DayEndReport:NotFound";
    public const string DayEndReportAlreadyExists = "Shared:DayEndReport:AlreadyExists";
    public const string DayEndReportBusinessDayNotClosed = "Shared:DayEndReport:BusinessDayNotClosed";

    /* ========================================
     * USER PIN
     * ======================================== */
    public const string UserPinAlreadySet = "Shared:UserPin:AlreadySet";
    public const string UserPinNotSet = "Shared:UserPin:NotSet";
    public const string UserPinInvalidCurrent = "Shared:UserPin:InvalidCurrent";
    public const string UserPinInvalidFormat = "Shared:UserPin:InvalidFormat";

    /* ========================================
     * USER PASSWORD
     * ======================================== */
    /// <summary>Yönetici kendi parolasını bu uçtan sıfırlayamaz - mevcut parola kontrolünü atlatmış olurdu.</summary>
    public const string UserPasswordCannotResetSelf = "Shared:UserPassword:CannotResetSelf";

    /// <summary>Hedef kullanıcı, çağıranın yetkili olduğu şubelerin hiçbirinde değil.</summary>
    public const string UserPasswordUserOutOfScope = "Shared:UserPassword:UserOutOfScope";

    /* ========================================
     * SESSION LOCK
     * ======================================== */
    public const string SessionNotLocked = "Shared:SessionLock:NotLocked";
    public const string SessionInvalidPin = "Shared:SessionLock:InvalidPin";
    public const string SessionPinAttemptsExceeded = "Shared:SessionLock:PinAttemptsExceeded";

    /* ========================================
     * BRANCH SECURITY SETTINGS
     * ======================================== */
    public const string InvalidInactivityLockTimeoutMinutes = "Shared:BranchSecuritySettings:InvalidInactivityLockTimeoutMinutes";

    /* ========================================
     * TENANT DOMAIN
     * ======================================== */
    public const string TenantDomainInvalidHostname = "Shared:TenantDomain:InvalidHostname";
    public const string TenantDomainRootDomainNotAllowed = "Shared:TenantDomain:RootDomainNotAllowed";
    public const string TenantDomainDuplicateHostname = "Shared:TenantDomain:DuplicateHostname";
    public const string TenantDomainNotFound = "Shared:TenantDomain:NotFound";

    /* ========================================
     * ONBOARDING
     * ======================================== */
    /// <summary>Davet token'ı doğrulaması kiracı bağlamı olmadan (host tarafında) yapılamaz.</summary>
    public const string OnboardingTenantRequired = "Shared:Onboarding:TenantRequired";

    /// <summary>Kurulumu tamamlamış bir kiracıya yeniden davet gönderilemez; link kalıcı bir arka kapıya dönüşürdü.</summary>
    public const string OnboardingAlreadyCompleted = "Shared:Onboarding:AlreadyCompleted";

    /// <summary>Adım sırası atlanamaz; ör. parola belirlenmeden PIN adımı gönderilemez.</summary>
    public const string OnboardingStepOutOfOrder = "Shared:Onboarding:StepOutOfOrder";

    /// <summary>Zorunlu adımlar tamamlanmadan wizard bitirilemez.</summary>
    public const string OnboardingStepsIncomplete = "Shared:Onboarding:StepsIncomplete";

    /* ========================================
     * TENANT PROFILE
     * ======================================== */
    /// <summary>Profil kiracı bağlamı olmadan okunamaz/yazılamaz.</summary>
    public const string TenantProfileTenantRequired = "Shared:TenantProfile:TenantRequired";

    public const string TenantProfileInvalidContactEmail = "Shared:TenantProfile:InvalidContactEmail";
    public const string TenantProfileInvalidBillingEmail = "Shared:TenantProfile:InvalidBillingEmail";
    public const string TenantProfileInvalidPhone = "Shared:TenantProfile:InvalidPhone";

    /// <summary>Vergi kimliği sağlama basamağını tutturmuyor (TCKN veya VKN algoritması).</summary>
    public const string TenantProfileInvalidTaxNumber = "Shared:TenantProfile:InvalidTaxNumber";

    /// <summary>Vergi kimliği verilmiş ama tüzel kişilik tipi seçilmemiş - hangi algoritmayla doğrulanacağı belirsiz.</summary>
    public const string TenantProfileLegalEntityTypeRequired = "Shared:TenantProfile:LegalEntityTypeRequired";

    public const string TenantProfileInvalidSeatCapacity = "Shared:TenantProfile:InvalidSeatCapacity";
    public const string TenantProfileInvalidBranchCount = "Shared:TenantProfile:InvalidBranchCount";

    /// <summary>İletişim e-postası girilmeden doğrulanmış olarak işaretlenemez.</summary>
    public const string TenantProfileContactEmailMissing = "Shared:TenantProfile:ContactEmailMissing";

    /// <summary>Sözleşme onayı sürümsüz kaydedilemez - hangi metnin kabul edildiği belirsiz kalırdı.</summary>
    public const string TenantProfileTermsVersionRequired = "Shared:TenantProfile:TermsVersionRequired";

    /// <summary>Gönderilen sözleşme sürümü güncel sürümle uyuşmuyor (ör. kullanıcı eski bir sayfayı açık bırakmış).</summary>
    public const string TenantProfileTermsVersionMismatch = "Shared:TenantProfile:TermsVersionMismatch";

    /* ========================================
     * FEATURE MANAGEMENT
     * ======================================== */
    public const string ReportRequiresDisabledModule = "Shared:Feature:ReportRequiresDisabledModule";

    /* ========================================
     * QUOTA
     * ======================================== */
    public const string QuotaExceeded = "Shared:Quota:Exceeded";

    /* ========================================
     * DEVICE COMMAND QUEUE
     * ======================================== */
    public const string DeviceCommandNotClaimable = "Shared:DeviceCommand:NotClaimable";
    public const string DeviceCommandAlreadyCompleted = "Shared:DeviceCommand:AlreadyCompleted";
    public const string DeviceCommandNotResolvable = "Shared:DeviceCommand:NotResolvable";
    public const string DeviceCommandLeaseLost = "Shared:DeviceCommand:LeaseLost";

    /* ========================================
     * SITE CONTROLLER (KUTU) KAYDI
     * ======================================== */
    public const string SiteControllerBoxNotActive = "Shared:SiteControllerBox:NotActive";
    public const string SiteControllerBoxRevoked = "Shared:SiteControllerBox:Revoked";
    public const string EnrollmentTokenAlreadyUsed = "Shared:EnrollmentToken:AlreadyUsed";
    public const string EnrollmentTokenExpired = "Shared:EnrollmentToken:Expired";
    public const string EnrollmentTokenInvalid = "Shared:EnrollmentToken:Invalid";
    public const string SiteControllerBoxAlreadyExistsForBranch = "Shared:SiteControllerBox:AlreadyExistsForBranch";
}
