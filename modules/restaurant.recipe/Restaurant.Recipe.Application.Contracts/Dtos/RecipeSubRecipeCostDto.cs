using System;

namespace Restaurant.Recipes.Dtos
{
    public class RecipeSubRecipeCostDto
    {
        public Guid SubRecipeId { get; set; }
        public string SubRecipeName { get; set; }

        /// <summary>bkz. REST-202 - alt reçetenin OutputIngredientDefinitionId != null olmasından türetilir.</summary>
        public bool IsStockTracked { get; set; }
        public decimal Quantity { get; set; }
        public decimal TotalCost { get; set; }
    }
}
