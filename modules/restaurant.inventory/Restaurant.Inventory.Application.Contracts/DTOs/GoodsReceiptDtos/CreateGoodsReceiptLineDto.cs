using System;
using System.ComponentModel.DataAnnotations;

namespace Restaurant.Inventory.Dtos.GoodsReceiptDtos
{
    public class CreateGoodsReceiptLineDto
    {
        [Required]
        public int PurchaseOrderLineId { get; set; }

        /// <summary>Kabul edilen miktar, sipariş satırının PurchaseUnitCode'u cinsinden.</summary>
        [Range(0.0001, double.MaxValue)]
        public decimal Quantity { get; set; }

        /// <summary>Fatura/irsaliyedeki gerçekleşen birim fiyat, KDV HARİÇ.</summary>
        [Range(0, double.MaxValue)]
        public decimal UnitPrice { get; set; }

        [Range(0, 100)]
        public decimal TaxRate { get; set; }

        /// <summary>bkz. REST-176 - opsiyonel parti no. ExpirationDate doluyken zorunludur.</summary>
        [StringLength(100)]
        public string BatchNumber { get; set; }

        /// <summary>bkz. BatchNumber.</summary>
        public DateTime? ExpirationDate { get; set; }
    }
}
