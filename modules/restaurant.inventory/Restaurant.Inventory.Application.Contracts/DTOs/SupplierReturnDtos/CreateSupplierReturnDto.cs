using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;

namespace Restaurant.Inventory.Dtos.SupplierReturnDtos
{
    public class CreateSupplierReturnDto
    {
        [Required]
        public Guid GoodsReceiptId { get; set; }

        [Required]
        public DateTime ReturnDate { get; set; }

        [Required]
        public string DocumentNumber { get; set; }

        public string? Notes { get; set; }

        // Boş liste, DTO seviyesinde değil AppService'te (Inventory:SupplierReturnMustHaveAtLeastOneLine
        // ile) reddedilir - bkz. CreateGoodsReceiptDto ile aynı gerekçe.
        public List<CreateSupplierReturnLineDto> Lines { get; set; } = new();
    }
}
