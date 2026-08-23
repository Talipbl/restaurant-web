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
}
