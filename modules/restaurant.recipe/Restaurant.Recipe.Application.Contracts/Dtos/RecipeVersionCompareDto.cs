using System;
using System.Collections.Generic;

namespace Restaurant.Recipes.Dtos
{
    /// <summary>bkz. REST-177 - iki reçete versiyonu (veya versiyon + canlı) arasındaki içerik ve maliyet farkı - GÜNCEL malzeme fiyatlarıyla hesaplanır (bkz. RecipeAppService.CompareVersionsAsync dokümanı).</summary>
    public class RecipeVersionCompareDto
    {
        public Guid RecipeId { get; set; }

        public int FromVersionNumber { get; set; }
        public DateTime FromValidFrom { get; set; }
        public DateTime? FromValidTo { get; set; }
        public bool IsFromCurrent { get; set; }
        public decimal FromCostPerPortion { get; set; }

        public int ToVersionNumber { get; set; }
        public DateTime ToValidFrom { get; set; }
        public DateTime? ToValidTo { get; set; }
        public bool IsToCurrent { get; set; }
        public decimal ToCostPerPortion { get; set; }

        public string Currency { get; set; }
        public decimal CostPerPortionDifference { get; set; }

        public List<RecipeItemCostDto> AddedItems { get; set; } = new();
        public List<RecipeItemCostDto> RemovedItems { get; set; } = new();
        public List<RecipeVersionItemChangeDto> ChangedItems { get; set; } = new();

        public List<RecipeSubRecipeCostDto> AddedSubRecipes { get; set; } = new();
        public List<RecipeSubRecipeCostDto> RemovedSubRecipes { get; set; } = new();
        public List<RecipeVersionSubRecipeChangeDto> ChangedSubRecipes { get; set; } = new();
    }
}
