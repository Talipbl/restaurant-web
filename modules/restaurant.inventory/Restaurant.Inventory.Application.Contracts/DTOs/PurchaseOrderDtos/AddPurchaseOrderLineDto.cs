using System;
using System.ComponentModel.DataAnnotations;

namespace Restaurant.Inventory.Dtos.PurchaseOrderDtos
{
    public class AddPurchaseOrderLineDto
    {
        [Required]
        public Guid IngredientDefinitionId { get; set; }

        [Range(0.0001, double.MaxValue)]
        public decimal Quantity { get; set; }

        [Required]
        [StringLength(SupplierIngredientConsts.MaxPurchaseUnitCodeLength)]
        public string PurchaseUnitCode { get; set; }

        [Range(0, double.MaxValue)]
        public decimal UnitPrice { get; set; }

        [Range(0, 100)]
        public decimal TaxRate { get; set; }
    }
}
