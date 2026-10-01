using System;

namespace Restaurant.Inventory.Dtos.StockTransferDtos
{
    public class CreateStockTransferLineDto
    {
        public Guid IngredientDefinitionId { get; set; }

        public decimal SentQuantity { get; set; }

        public string UnitCode { get; set; }
    }
}
