using System;
using System.ComponentModel.DataAnnotations;

namespace Restaurant.Recipes.Dtos
{
    public class CreateRecipeSubRecipeDto
    {
        [Required]
        public Guid SubRecipeId { get; set; }

        /// <summary>Alt reçetenin KENDİ PortionUnit'i cinsinden - bkz. RecipeSubRecipe.Quantity.</summary>
        [Required]
        [Range(0.0001, double.MaxValue)]
        public decimal Quantity { get; set; }

        public string? Notes { get; set; }

        public int DisplayOrder { get; set; }
    }
}
