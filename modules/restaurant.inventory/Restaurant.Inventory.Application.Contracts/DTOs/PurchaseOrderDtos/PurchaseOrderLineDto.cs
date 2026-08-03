using System;

namespace Restaurant.Inventory.Dtos.PurchaseOrderDtos
{
    public class PurchaseOrderLineDto
    {
        public int Id { get; set; }

        public Guid IngredientDefinitionId { get; set; }

        public string IngredientName { get; set; }

        public string IngredientCode { get; set; }

        public string BaseUnitCode { get; set; }

        public decimal Quantity { get; set; }

        public string PurchaseUnitCode { get; set; }

        /// <summary>Alış birimi başına fiyat, KDV hariç.</summary>
        public decimal UnitPrice { get; set; }

        public decimal TaxRate { get; set; }

        public decimal LineNetAmount { get; set; }

        public decimal LineTaxAmount { get; set; }

        public decimal LineTotalAmount => LineNetAmount + LineTaxAmount;
    }
}
