using System;
using System.Collections.Generic;

namespace Restaurant.Recipes.Dtos
{
    /// <summary>
    /// Reçete maliyet detayı (raporlama için)
    /// </summary>
    public class RecipeCostDto
    {
        public Guid RecipeId { get; set; }
        public string RecipeName { get; set; }
        public Guid ProductId { get; set; }
        public string ProductName { get; set; }

        public decimal TotalCost { get; set; }
        public decimal CostPerPortion { get; set; }
        public string Currency { get; set; }

        public List<RecipeItemCostDto> ItemCosts { get; set; }

        public List<RecipeSubRecipeCostDto> SubRecipeCosts { get; set; } = new();
    }
}
