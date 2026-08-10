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

        /// <summary>bkz. REST-202 - artık ayrı bir bayrak değil, alt reçetenin OutputIngredientDefinitionId != null olmasından TÜRETİLİR (salt okunur, RecipeAppService tarafından doldurulur).</summary>
        public bool IsStockTracked { get; set; }

        /// <summary>Cross-entity data - alt reçetenin KENDİ OutputIngredientDefinitionId'si (salt okunur).</summary>
        public Guid? IngredientDefinitionId { get; set; }

        // Cross-module data (yalnızca IsStockTracked=true iken dolu)
        public string? IngredientDefinitionName { get; set; }

        public decimal Quantity { get; set; }

        public int DisplayOrder { get; set; }

        public string? Notes { get; set; }
    }
}
