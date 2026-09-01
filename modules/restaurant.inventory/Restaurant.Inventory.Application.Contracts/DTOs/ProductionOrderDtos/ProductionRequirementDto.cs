using System;

namespace Restaurant.Inventory.Dtos.ProductionOrderDtos
{
    /// <summary>Tek bir bileşenin ihtiyaç satırını temsil eder.</summary>
    public class ProductionRequirementDto
    {
        public Guid IngredientDefinitionId { get; set; }

        public string IngredientName { get; set; } = string.Empty;

        public string UnitCode { get; set; } = string.Empty;

        public decimal NetQuantity { get; set; }

        public decimal WasteRate { get; set; }

        public decimal GrossQuantity { get; set; }

        /// <summary>Donmuş şubede ViewSystemStock izni yoksa null döner.</summary>
        public decimal? CurrentStock { get; set; }

        /// <summary>CurrentStock ile aynı gizlilik kuralını uygular.</summary>
        public bool? IsStockSufficient { get; set; }

        public decimal EstimatedUnitCost { get; set; }

        public decimal EstimatedTotalCost { get; set; }
    }
}
