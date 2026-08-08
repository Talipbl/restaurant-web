using System;

namespace Restaurant.Inventory.Dtos.StockTransferDtos
{
    public class StockTransferLineDto
    {
        public int Id { get; set; }

        public Guid IngredientDefinitionId { get; set; }

        public string IngredientName { get; set; }

        public string IngredientCode { get; set; }

        public decimal SentQuantity { get; set; }

        public decimal? ReceivedQuantity { get; set; }

        public string UnitCode { get; set; }

        public decimal UnitCostAtSend { get; set; }

        public decimal? TransferLossQuantity { get; set; }

        public decimal? TransferLossAmount { get; set; }
    }
}
