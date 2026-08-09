using System;
using Volo.Abp.Application.Dtos;

namespace Restaurant.Recipes.Dtos
{
    public class RecipeSubRecipeDto : EntityDto<Guid>
    {
        public Guid SubRecipeId { get; set; }

        // Cross-entity data (alt reçetenin kendisinden)
        public string SubRecipeName { get; set; }
        public decimal SubRecipePortionSize { get; set; }
        public string SubRecipePortionUnit { get; set; }

        public bool IsStockTracked { get; set; }

        public Guid? IngredientDefinitionId { get; set; }

        // Cross-module data (yalnızca IsStockTracked=true iken dolu)
        public string? IngredientDefinitionName { get; set; }

        public decimal Quantity { get; set; }

        public string? UnitCode { get; set; }

        public int DisplayOrder { get; set; }

        public string? Notes { get; set; }
    }
}
