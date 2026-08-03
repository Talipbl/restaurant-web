using System;
using System.ComponentModel.DataAnnotations;

namespace Restaurant.Inventory.Dtos.PurchaseOrderDtos
{
    public class CreatePurchaseOrderDto
    {
        [Required]
        public Guid SupplierId { get; set; }

        public DateTime OrderDate { get; set; } = DateTime.UtcNow.Date;

        public DateTime? ExpectedDeliveryDate { get; set; }

        [Required]
        [StringLength(PurchaseOrderConsts.MaxCurrencyLength)]
        public string Currency { get; set; } = "TRY";

        [StringLength(PurchaseOrderConsts.MaxNotesLength)]
        public string? Notes { get; set; }
    }
}
