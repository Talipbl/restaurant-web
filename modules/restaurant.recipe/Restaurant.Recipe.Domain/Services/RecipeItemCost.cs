using System;

namespace Restaurant.Recipes.Services
{
    public class RecipeItemCost
    {
        public Guid IngredientDefinitionId { get; set; }
        public string IngredientName { get; set; }
        public decimal Quantity { get; set; }
        public string UnitCode { get; set; }
        public decimal QuantityInBaseUnit { get; set; }
        public string BaseUnitCode { get; set; }
        public decimal UnitCost { get; set; }
        public decimal TotalCost { get; set; }
        public decimal WastePercentage { get; set; }
    }
}
