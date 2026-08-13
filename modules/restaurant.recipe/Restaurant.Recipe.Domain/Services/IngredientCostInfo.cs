using System;

namespace Restaurant.Recipes.Services
{
    /// <summary>
    /// Ingredient maliyet bilgisi (Application layer'dan gelecek)
    /// </summary>
    public class IngredientCostInfo
    {
        public Guid IngredientDefinitionId { get; set; }
        public string IngredientName { get; set; }
        public string BaseUnitCode { get; set; }
        public decimal UnitCost { get; set; }

        /// <summary>
        /// Birim dönüşüm faktörü: 1 item.UnitCode = ConversionFactor * BaseUnit
        /// Örn: item.UnitCode="g", BaseUnit="kg" => ConversionFactor=0.001
        /// </summary>
        public decimal ConversionFactor { get; set; }

        public string Currency { get; set; }
        public decimal WastePercentage { get; set; }
    }
}
