using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;

namespace Restaurant.Inventory.DTOs
{
    public class CreateIngredientDto
    {
        [Required]
        [StringLength(200)]
        public string Name { get; set; }

        [Required]
        [StringLength(50)]
        public string Code { get; set; }

        [StringLength(1000)]
        public string Description { get; set; }

        [Required]
        [StringLength(10)]
        public string BaseUnitCode { get; set; } // "kg", "lt", "pcs" etc.

        [Required]
        [Range(0, double.MaxValue)]
        public decimal UnitCost { get; set; }

        [StringLength(3)]
        public string Currency { get; set; } = "TRY";

        [Range(0, double.MaxValue)]
        public decimal ReorderPoint { get; set; } = 0;

        [Range(0, double.MaxValue)]
        public decimal? TargetStockLevel { get; set; }

        public Guid? PreferredSupplierId { get; set; }

        public int? LeadTimeDays { get; set; }

        public List<CreateIngredientUnitConversionDto> UnitConversions { get; set; }
    }
}
