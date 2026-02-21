using System;

namespace Restaurant.Inventory.DTOs
{
    public class StockTransactionDto
    {
        public Guid Id { get; set; }
        public Guid IngredientId { get; set; }
        public string IngredientName { get; set; } // Cross-module
        public decimal Quantity { get; set; }
        public int Type { get; set; }
        public string ReferenceNumber { get; set; }
        public string Notes { get; set; }
        public decimal UnitCost { get; set; }
        public DateTime CreationTime { get; set; }
    }
}
