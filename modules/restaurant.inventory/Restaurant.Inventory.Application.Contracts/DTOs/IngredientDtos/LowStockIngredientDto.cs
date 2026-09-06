using System;

namespace Restaurant.Inventory.Dtos.IngredientDtos
{
    /// <summary>
    /// Ambient şubede kritik seviyenin (ReorderPoint) altındaki bir ingredient satırı.
    /// PreferredSupplierId/Name üzerinden istemci tarafında tedarikçiye göre gruplanabilir.
    /// </summary>
    public class LowStockIngredientDto
    {
        public Guid Id { get; set; }

        public Guid IngredientDefinitionId { get; set; }

        public string Name { get; set; }

        public string Code { get; set; }

        public string BaseUnitCode { get; set; }

        public decimal CurrentStock { get; set; }

        public decimal ReorderPoint { get; set; }

        public decimal? TargetStockLevel { get; set; }

        public decimal SuggestedOrderQuantity { get; set; }

        public Guid? PreferredSupplierId { get; set; }

        public string PreferredSupplierName { get; set; }

        public int? LeadTimeDays { get; set; }
    }
}
