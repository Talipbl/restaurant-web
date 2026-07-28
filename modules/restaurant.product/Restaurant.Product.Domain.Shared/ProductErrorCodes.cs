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
     * PRODUCT CATEGORY APP SERVICE
     * ======================================== */
    public const string DuplicateCategoryCode = "Product:DuplicateCategoryCode";
    public const string ParentCategoryNotFound = "Product:ParentCategoryNotFound";
    public const string SelfReferencingCategory = "Product:SelfReferencingCategory";
    public const string CategoryHasChildren = "Product:CategoryHasChildren";
}
