using System.Collections.Generic;

namespace Restaurant.Recipes.Services
{
    /// <summary>
    /// Reçete maliyet hesaplama sonucu
    /// </summary>
    public class RecipeCostResult
    {
        /// <summary>Items + SubRecipeCosts toplamı (bkz. REST-174 - RecipeAppService.CalculateCostRecursiveAsync).</summary>
        public decimal TotalCost { get; set; }
        public decimal CostPerPortion { get; set; }
        public string Currency { get; set; }
        public List<RecipeItemCost> ItemCosts { get; set; }
        public List<RecipeSubRecipeCost> SubRecipeCosts { get; set; } = new();
    }
}
