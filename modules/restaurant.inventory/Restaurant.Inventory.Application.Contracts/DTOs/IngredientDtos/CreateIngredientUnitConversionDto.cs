using System;
using System.ComponentModel.DataAnnotations;

namespace Restaurant.Inventory.Dtos.IngredientDtos
{
    public class CreateIngredientUnitConversionDto
    {
        [Required]
        [StringLength(10)]
        public string UnitCode { get; set; }

        /// <summary>
        /// Aynı UnitType içindeki standart metrik birimler (kg/g, lt/ml) için opsiyoneldir;
        /// sunucu tarafında otomatik hesaplanır. Farklı ölçü tipleri (örn. pcs -> kg) için zorunludur.
        /// </summary>
        [Range(0.000001, double.MaxValue)]
        public decimal? ConversionFactor { get; set; }

        public bool IsForPurchase { get; set; } = true;
        public bool IsForRecipe { get; set; } = true;
    }
}
