namespace Restaurant.Inventory.Dtos.IngredientDtos
{
    public class IngredientUnitConversionDto
    {
        public string UnitCode { get; set; }
        public string UnitName { get; set; }
        public int UnitType { get; set; }
        public decimal ConversionFactor { get; set; }
        public bool IsForPurchase { get; set; }
        public bool IsForRecipe { get; set; }
    }
}
