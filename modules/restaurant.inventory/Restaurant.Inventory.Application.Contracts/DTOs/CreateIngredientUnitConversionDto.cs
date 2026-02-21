using System;
using System.ComponentModel.DataAnnotations;

namespace Restaurant.Inventory.DTOs
{
    public class CreateIngredientUnitConversionDto
    {
        [Required]
        [StringLength(10)]
        public string UnitCode { get; set; }

        [Required]
        [Range(0.000001, double.MaxValue)]
        public decimal ConversionFactor { get; set; }

        public bool IsForPurchase { get; set; } = true;
        public bool IsForRecipe { get; set; } = true;
    }
}
