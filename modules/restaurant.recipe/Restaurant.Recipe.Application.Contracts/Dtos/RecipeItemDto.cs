using System;
using System.Text;

namespace Restaurant.Recipe.Dtos
{
    public class RecipeItemDto
    {
        public Guid Id { get; set; }
        public Guid IngredientId { get; set; }

        // Cross-module data (Ingredient'ten)
        public string IngredientName { get; set; }
        public string IngredientCode { get; set; }

        public decimal Quantity { get; set; }
        public string UnitCode { get; set; }
        public int DisplayOrder { get; set; }
        public string Notes { get; set; }
    }
}
