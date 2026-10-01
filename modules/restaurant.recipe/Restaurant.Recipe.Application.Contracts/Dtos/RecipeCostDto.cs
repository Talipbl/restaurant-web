using System;
using System.Collections.Generic;

namespace Restaurant.Recipes.Dtos
{
    /// <summary>
    /// Reçete maliyet detayı (raporlama için)
    /// </summary>
    public class RecipeCostDto
    {
        public Guid RecipeId { get; set; }
        public string RecipeName { get; set; }

        /// <summary>bkz. REST-202/203 - reçetenin çıktısı ProductVariant ise dolu.</summary>
        public Guid? OutputProductVariantId { get; set; }
        public string? OutputProductName { get; set; }

        /// <summary>bkz. REST-202 - reçetenin çıktısı stoklanan bir ara ürünse dolu.</summary>
        public Guid? OutputIngredientDefinitionId { get; set; }
        public string? OutputIngredientDefinitionName { get; set; }

        public decimal TotalCost { get; set; }
        public decimal CostPerPortion { get; set; }
        public string Currency { get; set; }

        public List<RecipeItemCostDto> ItemCosts { get; set; }

        public List<RecipeSubRecipeCostDto> SubRecipeCosts { get; set; } = new();
    }
}
