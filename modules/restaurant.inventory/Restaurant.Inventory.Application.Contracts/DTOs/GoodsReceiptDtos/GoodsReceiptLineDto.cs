using System;

namespace Restaurant.Inventory.Dtos.GoodsReceiptDtos
{
    public class GoodsReceiptLineDto
    {
        public int Id { get; set; }

        public int PurchaseOrderLineId { get; set; }

        public Guid IngredientDefinitionId { get; set; }

        public string IngredientName { get; set; }

        public string IngredientCode { get; set; }

        public decimal Quantity { get; set; }

        public string PurchaseUnitCode { get; set; }

        /// <summary>Fatura/irsaliyedeki gerçekleşen birim fiyat, KDV hariç.</summary>
        public decimal UnitPrice { get; set; }

        public decimal TaxRate { get; set; }

        public decimal LineNetAmount { get; set; }

        public decimal LineTaxAmount { get; set; }

        public decimal LineTotalAmount => LineNetAmount + LineTaxAmount;

        public bool IsOverReceipt { get; set; }

        public decimal? PriceDeviationPercent { get; set; }

        public string BatchNumber { get; set; }

        public DateTime? ExpirationDate { get; set; }
    }
}
