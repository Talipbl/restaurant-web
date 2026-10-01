using System;
using System.Collections.Generic;

namespace Restaurant.Recipes.Dtos
{
    /// <summary>bkz. REST-177 - belirli bir tarihte geçerli olan reçete içeriği (canlı ya da kapanmış bir versiyon).</summary>
    public class RecipeVersionDetailDto
    {
        public Guid RecipeId { get; set; }
        public int VersionNumber { get; set; }
        public DateTime ValidFrom { get; set; }

        /// <summary>Hâlâ açık (canlı, güncel) ise null.</summary>
        public DateTime? ValidTo { get; set; }

        public bool IsCurrent { get; set; }

        public decimal PortionSize { get; set; }
        public string PortionUnit { get; set; }

        public Guid? OutputIngredientDefinitionId { get; set; }
        public string? OutputIngredientDefinitionName { get; set; }

        public List<RecipeItemDto> Items { get; set; } = new();
        public List<RecipeSubRecipeDto> SubRecipes { get; set; } = new();
    }
}
