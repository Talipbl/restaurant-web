using System;

namespace Restaurant.Recipes.Dtos
{
    public class RecipeSubRecipeCostDto
    {
        public Guid SubRecipeId { get; set; }
        public string SubRecipeName { get; set; }
        public bool IsStockTracked { get; set; }
        public decimal Quantity { get; set; }
        public string? UnitCode { get; set; }
        public decimal TotalCost { get; set; }
    }
}
