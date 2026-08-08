using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;

namespace Restaurant.Inventory.Dtos.GoodsReceiptDtos
{
    public class CreateGoodsReceiptDto
    {
        [Required]
        public Guid PurchaseOrderId { get; set; }

        [Required]
        public DateTime ReceiptDate { get; set; }

        [Required]
        public string DocumentNumber { get; set; }

        public string? Notes { get; set; }

        // Boş liste, DTO seviyesinde değil AppService'te (Inventory:GoodsReceiptMustHaveAtLeastOneLine
        // ile) reddedilir - generic bir doğrulama hatası yerine anlamlı bir iş kuralı hatası vermek için.
        public List<CreateGoodsReceiptLineDto> Lines { get; set; } = new();
    }
}
