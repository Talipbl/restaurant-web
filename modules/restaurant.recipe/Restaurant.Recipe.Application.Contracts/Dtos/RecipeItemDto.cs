using System;
using System.Text;
using Volo.Abp.Application.Dtos;

namespace Restaurant.Recipes.Dtos
{
    public class RecipeItemDto : EntityDto<Guid>
    {
        public Guid IngredientDefinitionId { get; set; }

        // Cross-module data (Ingredient'ten)
        public string IngredientName { get; set; }
        public string IngredientCode { get; set; }

        public decimal Quantity { get; set; }
        public string UnitCode { get; set; }
        public int DisplayOrder { get; set; }
        public string Notes { get; set; }
    }
}
