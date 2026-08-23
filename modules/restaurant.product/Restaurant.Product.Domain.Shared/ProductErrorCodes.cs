namespace Restaurant.Products;

public static class ProductErrorCodes
{
    /* ========================================
     * PRODUCT MANAGER
     * ======================================== */
    public const string CategoryNotFound = "Product:CategoryNotFound";
    public const string DuplicateCode = "Product:DuplicateCode";
    public const string InsufficientProfitMargin = "Product:InsufficientProfitMargin";
    public const string ProductHasActiveRecipe = "Product:ProductHasActiveRecipe";

    /* ========================================
     * PRODUCT VARIANT (REST-203)
     * ======================================== */
    public const string DuplicateVariantCode = "Product:DuplicateVariantCode";
    public const string CannotDeleteLastVariant = "Product:CannotDeleteLastVariant";
    public const string VariantNotFound = "Product:VariantNotFound";

    /* ========================================
     * PRODUCT CATEGORY APP SERVICE
     * ======================================== */
    public const string DuplicateCategoryCode = "Product:DuplicateCategoryCode";
    public const string ParentCategoryNotFound = "Product:ParentCategoryNotFound";
    public const string SelfReferencingCategory = "Product:SelfReferencingCategory";
    public const string CategoryHasChildren = "Product:CategoryHasChildren";

    /* ========================================
     * STOCK MODE (REST-200)
     * ======================================== */
    public const string DirectStockLinkRequiresIngredientDefinition = "Product:DirectStockLinkRequiresIngredientDefinition";
    public const string DirectStockLinkRequiresQuantity = "Product:DirectStockLinkRequiresQuantity";
    public const string DirectStockLinkRequiresUnitCode = "Product:DirectStockLinkRequiresUnitCode";
    public const string NonDirectStockLinkCannotHaveStockFields = "Product:NonDirectStockLinkCannotHaveStockFields";
    public const string StockIngredientDefinitionNotFound = "Product:StockIngredientDefinitionNotFound";
    public const string StockUnitIncompatible = "Product:StockUnitIncompatible";

    /* ========================================
     * MODIFIER GROUPS (REST-183)
     * ======================================== */
    public const string DuplicateModifierGroupCode = "Product:DuplicateModifierGroupCode";
    public const string ModifierGroupRequiresAtLeastOneOption = "Product:ModifierGroupRequiresAtLeastOneOption";

    /* ========================================
     * MENU / PRODUCT COMPONENT (REST-184)
     * ======================================== */
    public const string DuplicateMenuCode = "Product:DuplicateMenuCode";
    public const string CircularComponentReference = "Product:CircularComponentReference";
    public const string ComponentDepthExceeded = "Product:ComponentDepthExceeded";

    /* ========================================
     * CAMPAIGN (REST-185)
     * ======================================== */
    public const string DuplicateCampaignCode = "Product:DuplicateCampaignCode";
    public const string InvalidCampaignDiscountValue = "Product:InvalidCampaignDiscountValue";
    public const string CampaignValidToBeforeValidFrom = "Product:CampaignValidToBeforeValidFrom";

    /* ========================================
     * DEPARTMENT (REST-218)
     * ======================================== */
    public const string DepartmentNotFound = "Product:DepartmentNotFound";
    public const string DepartmentHasAssignedVariants = "Product:DepartmentHasAssignedVariants";
}
