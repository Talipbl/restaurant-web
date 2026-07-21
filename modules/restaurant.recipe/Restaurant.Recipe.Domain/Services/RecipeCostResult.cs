using System.Collections.Generic;

namespace Restaurant.Recipes.Services
{
    /// <summary>
    /// Reçete maliyet hesaplama sonucu
    /// </summary>
    public class RecipeCostResult
    {
        public decimal TotalCost { get; set; }
        public decimal CostPerPortion { get; set; }
        public string Currency { get; set; }
        public List<RecipeItemCost> ItemCosts { get; set; }
    }
}
