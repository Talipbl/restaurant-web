using System;

namespace Restaurant.Recipes.Services
{
    /// <summary>Bir alt reçete bağlantısının üst reçetenin toplam maliyetine katkısı (bkz. REST-174).</summary>
    public class RecipeSubRecipeCost
    {
        public Guid SubRecipeId { get; set; }
        public string SubRecipeName { get; set; }

        /// <summary>bkz. REST-202 - çağıran tarafından alt reçetenin OutputIngredientDefinitionId != null olmasından türetilir.</summary>
        public bool IsStockTracked { get; set; }
        public decimal Quantity { get; set; }
        public decimal TotalCost { get; set; }
    }
}
