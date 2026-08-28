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

    /* ========================================
     * BUSINESS DAY
     * ======================================== */
    public const string BusinessDayNotOpen = "Shared:BusinessDay:NotOpen";
    public const string BusinessDayAlreadyOpen = "Shared:BusinessDay:AlreadyOpen";
    public const string BusinessDayPreviousDayNotClosed = "Shared:BusinessDay:PreviousDayNotClosed";
    public const string BusinessDayHasOpenOrders = "Shared:BusinessDay:HasOpenOrders";
    public const string BusinessDayAlreadyClosed = "Shared:BusinessDay:AlreadyClosed";
    public const string BusinessDayInvalidStartHour = "Shared:BusinessDay:InvalidStartHour";

    /// <summary>bkz. REST-216 - açık kasa oturumu varken gün sonu alınamaz.</summary>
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
     * USER PIN (REST-230)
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
     * FEATURE MANAGEMENT
     * ======================================== */
    public const string ReportRequiresDisabledModule = "Shared:Feature:ReportRequiresDisabledModule";

    /* ========================================
     * QUOTA
     * ======================================== */
    public const string QuotaExceeded = "Shared:Quota:Exceeded";
}
