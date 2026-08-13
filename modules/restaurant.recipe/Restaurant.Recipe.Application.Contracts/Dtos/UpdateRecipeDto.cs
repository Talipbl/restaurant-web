using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;

namespace Restaurant.Recipes.Dtos
{
    public class UpdateRecipeDto
    {
        /// <summary>bkz. Recipe.Name - opsiyonel, boş bırakılırsa ürün adı kullanılabilir.</summary>
        public string? Name { get; set; }

        public string Description { get; set; }

        [Range(0.01, double.MaxValue)]
        public decimal PortionSize { get; set; }

        [StringLength(20)]
        public string PortionUnit { get; set; }

        [Required]
        [MinLength(1)]
        public List<CreateRecipeItemDto> Items { get; set; }

        public List<CreateRecipeSubRecipeDto> SubRecipes { get; set; } = new();

        /// <summary>bkz. CreateRecipeDto.OutputIngredientDefinitionId.</summary>
        public Guid? OutputIngredientDefinitionId { get; set; }
    }
}
