using System.ComponentModel.DataAnnotations;

namespace Restaurant.Inventory.Dtos.SupplierReturnDtos
{
    public class CreateSupplierReturnLineDto
    {
        [Required]
        public int GoodsReceiptLineId { get; set; }

        /// <summary>İade edilen miktar, bağlı GoodsReceiptLine'ın PurchaseUnitCode'u cinsinden.</summary>
        [Range(0.0001, double.MaxValue)]
        public decimal Quantity { get; set; }

        [Required]
        public SupplierReturnReasonType ReasonType { get; set; }

        /// <summary>Yalnızca ReasonType=Other iken zorunlu.</summary>
        [StringLength(500)]
        public string? ReasonNote { get; set; }
    }
}
