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
}
