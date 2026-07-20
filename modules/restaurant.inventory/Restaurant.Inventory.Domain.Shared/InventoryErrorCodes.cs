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
}
