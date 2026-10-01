using System;
using System.ComponentModel.DataAnnotations;

namespace Restaurant.Inventory.Dtos.SupplierIngredientDtos
{
    public class UpdateSupplierIngredientDto
    {
        [Range(0, double.MaxValue)]
        public decimal UnitPrice { get; set; }

        [Range(0, 100)]
        public decimal TaxRate { get; set; }

        [Required]
        [StringLength(SupplierIngredientConsts.MaxCurrencyLength)]
        public string Currency { get; set; }

        [Required]
        [StringLength(SupplierIngredientConsts.MaxPurchaseUnitCodeLength)]
        public string PurchaseUnitCode { get; set; }

        public DateTime ValidFrom { get; set; }

        public DateTime? ValidTo { get; set; }

        [Range(0, double.MaxValue)]
        public decimal? MinimumOrderQuantity { get; set; }

        [Range(0, int.MaxValue)]
        public int? LeadTimeDays { get; set; }

        public bool IsActive { get; set; }
    }
}
