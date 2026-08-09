using System;

namespace Restaurant.Inventory.Dtos.ProductionOrderDtos
{
    public class ProductionOrderLineDto
    {
        public int Id { get; set; }

        public Guid IngredientDefinitionId { get; set; }

        public string IngredientName { get; set; } = string.Empty;

        public string UnitCode { get; set; } = string.Empty;

        public decimal NetQuantity { get; set; }

        public decimal WasteRate { get; set; }

        public decimal GrossQuantity { get; set; }

        public decimal UnitCost { get; set; }

        public decimal TotalCost { get; set; }
    }
}
