using System;

namespace Restaurant.Inventory.Dtos.ProductionOrderDtos
{
    /// <summary>
    /// Üretim ekranındaki reçete seçim dropdown'ı için: yalnızca OutputIngredientDefinitionId'si
    /// dolu (bkz. Recipe.OutputIngredientDefinitionId - REST-175) ve o anki şubede geçerli
    /// reçeteler listelenir.
    /// </summary>
    public class ProducibleRecipeDto
    {
        public Guid Id { get; set; }

        public string Name { get; set; } = string.Empty;

        public decimal PortionSize { get; set; }

        public string PortionUnit { get; set; } = string.Empty;

        public Guid OutputIngredientDefinitionId { get; set; }

        public string OutputIngredientName { get; set; } = string.Empty;
    }
}
