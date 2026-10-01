using System;

namespace Restaurant.Recipes.Dtos
{
    /// <summary>bkz. REST-177 - iki versiyon arasında miktarı değişen bir alt reçete bağlantısı.</summary>
    public class RecipeVersionSubRecipeChangeDto
    {
        public Guid SubRecipeId { get; set; }
        public string SubRecipeName { get; set; }
        public decimal OldQuantity { get; set; }
        public decimal NewQuantity { get; set; }
        public decimal OldCost { get; set; }
        public decimal NewCost { get; set; }
    }
}
