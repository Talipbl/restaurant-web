using System;
using System.ComponentModel.DataAnnotations;

namespace Restaurant.Recipes.Dtos
{
    public class CreateRecipeItemDto
    {
        [Required]
        public Guid IngredientDefinitionId { get; set; }

        [Required]
        [Range(0.01, double.MaxValue)]
        public decimal Quantity { get; set; }

        [Required]
        [StringLength(10)]
        public string UnitCode { get; set; }

        public string Notes { get; set; }

        public int DisplayOrder { get; set; }
    }
}
