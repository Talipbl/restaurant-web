using System;
using System.ComponentModel.DataAnnotations;

namespace Restaurant.Inventory.Dtos.SupplierIngredientDtos
{
    public class CreateSupplierIngredientDto
    {
        [Required]
        public Guid SupplierId { get; set; }

        [Required]
        public Guid IngredientDefinitionId { get; set; }

        /// <summary>
        /// Alış birimi başına fiyat, KDV HARİÇ.
        /// </summary>
        [Range(0, double.MaxValue)]
        public decimal UnitPrice { get; set; }

        [Range(0, 100)]
        public decimal TaxRate { get; set; }

        [Required]
        [StringLength(SupplierIngredientConsts.MaxCurrencyLength)]
        public string Currency { get; set; } = "TRY";

        [Required]
        [StringLength(SupplierIngredientConsts.MaxPurchaseUnitCodeLength)]
        public string PurchaseUnitCode { get; set; }

        public DateTime ValidFrom { get; set; } = DateTime.UtcNow.Date;

        /// <summary>
        /// null = açık uçlu.
        /// </summary>
        public DateTime? ValidTo { get; set; }

        [Range(0, double.MaxValue)]
        public decimal? MinimumOrderQuantity { get; set; }

        [Range(0, int.MaxValue)]
        public int? LeadTimeDays { get; set; }
    }
}
