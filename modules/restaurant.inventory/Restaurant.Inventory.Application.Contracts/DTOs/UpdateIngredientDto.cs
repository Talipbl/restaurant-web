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

        /// <summary>bkz. REST-179 - AllergenType enum değer adları (ör. "Gluten", "Milk").</summary>
        public List<string> AllergenNames { get; set; } = new();

        /// <summary>bkz. REST-179 - "per base unit" (UnitCost ile aynı konvansiyon).</summary>
        public decimal? CaloriesPerBaseUnit { get; set; }
        public decimal? ProteinPerBaseUnit { get; set; }
        public decimal? FatPerBaseUnit { get; set; }
        public decimal? CarbsPerBaseUnit { get; set; }

        /// <summary>
        /// Bu tanımın stok kaydı bulunması gereken şubeler. Null bırakılırsa mevcut kapsam
        /// korunur; boş gönderilirse aktif şube (yoksa düzenlenen kaydın şubesi) kullanılır.
        /// </summary>
        public List<Guid>? OrganizationUnitIds { get; set; }
    }
}
