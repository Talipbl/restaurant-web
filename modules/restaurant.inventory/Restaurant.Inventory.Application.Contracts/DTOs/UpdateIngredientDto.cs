using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;

namespace Restaurant.Inventory.Dtos
{
    public class UpdateIngredientDto
    {
        [Required]
        [StringLength(200)]
        public string Name { get; set; }

        [StringLength(1000)]
        public string Description { get; set; }

        [Required]
        [Range(0, double.MaxValue)]
        public decimal UnitCost { get; set; }

        [StringLength(3)]
        public string Currency { get; set; }

        [Range(0, double.MaxValue)]
        public decimal ReorderPoint { get; set; }

        [Range(0, double.MaxValue)]
        public decimal? TargetStockLevel { get; set; }

        public Guid? PreferredSupplierId { get; set; }

        public int? LeadTimeDays { get; set; }

        /// <summary>
        /// Fire oranı (%). Belirtilmezse InventorySettings.DefaultWasteRate ayarından alınır.
        /// </summary>
        [Range(0, 100)]
        public decimal? WastePercentage { get; set; }

        public List<CreateIngredientUnitConversionDto> UnitConversions { get; set; }
    }
}
