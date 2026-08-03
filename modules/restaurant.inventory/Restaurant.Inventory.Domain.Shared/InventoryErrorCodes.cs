namespace Restaurant.Inventory;

public static class InventoryErrorCodes
{
    /* ========================================
     * INGREDIENT
     * ======================================== */
    public const string InvalidWasteRate = "Inventory:InvalidWasteRate";

    /* ========================================
     * UNIT CONVERSION
     * ======================================== */
    public const string ConversionUnitSameAsBaseUnit = "Inventory:ConversionUnitSameAsBaseUnit";
    public const string UnitConversionAlreadyExists = "Inventory:UnitConversionAlreadyExists";
    public const string ConversionFactorRequired = "Inventory:ConversionFactorRequired";
    public const string UnitConversionNotFound = "Inventory:UnitConversionNotFound";

    /* ========================================
     * INVENTORY MANAGER
     * ======================================== */
    public const string InsufficientStock = "Inventory:InsufficientStock";
    public const string BulkInsufficientStock = "Inventory:BulkInsufficientStock";
    public const string IngredientDefinitionNotFound = "Inventory:IngredientDefinitionNotFound";
    public const string StockConcurrencyConflict = "Inventory:StockConcurrencyConflict";
    public const string IngredientUsedInActiveRecipe = "Inventory:IngredientUsedInActiveRecipe";

    /* ========================================
     * ORDER COMPLETED EVENT HANDLER (REST-104/136)
     * ======================================== */
    public const string ProductHasNoActiveRecipeForSale = "Inventory:ProductHasNoActiveRecipeForSale";

    /* ========================================
     * INGREDIENT APP SERVICE
     * ======================================== */
    public const string DuplicateIngredientCode = "Inventory:DuplicateIngredientCode";
    public const string OrganizationUnitNotFound = "Inventory:OrganizationUnitNotFound";
    public const string InvalidUnit = "Inventory:InvalidUnit";

    /* ========================================
     * SUPPLIER APP SERVICE
     * ======================================== */
    public const string DuplicateSupplierCode = "Inventory:DuplicateSupplierCode";
    public const string DuplicateSupplierVknTckn = "Inventory:DuplicateSupplierVknTckn";

    /* ========================================
     * STOCK TRANSACTION APP SERVICE
     * ======================================== */
    public const string InvalidTransactionType = "Inventory:InvalidTransactionType";
    public const string QuantityCannotBeZero = "Inventory:QuantityCannotBeZero";
    public const string QuantityMustBePositive = "Inventory:QuantityMustBePositive";

    /* ========================================
     * SUPPLIER INGREDIENT APP SERVICE (REST-142)
     * ======================================== */
    public const string InvalidPurchaseUnitForIngredient = "Inventory:InvalidPurchaseUnitForIngredient";
    public const string OverlappingSupplierIngredientPriceRange = "Inventory:OverlappingSupplierIngredientPriceRange";
    public const string MultipleCurrentSupplierIngredientPricesFound = "Inventory:MultipleCurrentSupplierIngredientPricesFound";
    public const string SupplierIngredientCurrencyMismatch = "Inventory:SupplierIngredientCurrencyMismatch";
    public const string SupplierIngredientValidToBeforeValidFrom = "Inventory:SupplierIngredientValidToBeforeValidFrom";
}
