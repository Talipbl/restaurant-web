using System;

namespace Restaurant.Inventory.Dtos.SupplierReturnDtos
{
    public class SupplierReturnLineDto
    {
        public int Id { get; set; }

        public int GoodsReceiptLineId { get; set; }

        public Guid IngredientDefinitionId { get; set; }

        public string IngredientName { get; set; }

        public string IngredientCode { get; set; }

        public decimal Quantity { get; set; }

        public string PurchaseUnitCode { get; set; }

        /// <summary>bkz. REST-196 - iade anındaki güncel ortalama DEĞİL, malın kabul edildiği fiyat.</summary>
        public decimal UnitCostAtReceipt { get; set; }

        public SupplierReturnReasonType ReasonType { get; set; }

        public string? ReasonNote { get; set; }

        public decimal LineAmount { get; set; }
    }
}
