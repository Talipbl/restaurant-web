using System;

namespace Restaurant.Inventory.Dtos.ProductionOrderDtos
{
    /// <summary>bkz. PreviewProductionOrderDto - tek bir bileşenin ihtiyaç satırı (stok değişmeden hesaplanan tahmin).</summary>
    public class ProductionRequirementDto
    {
        public Guid IngredientDefinitionId { get; set; }

        public string IngredientName { get; set; } = string.Empty;

        public string UnitCode { get; set; } = string.Empty;

        public decimal NetQuantity { get; set; }

        public decimal WasteRate { get; set; }

        public decimal GrossQuantity { get; set; }

        public decimal CurrentStock { get; set; }

        public bool IsStockSufficient { get; set; }

        public decimal EstimatedUnitCost { get; set; }

        public decimal EstimatedTotalCost { get; set; }
    }
}
