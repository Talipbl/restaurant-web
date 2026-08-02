using System;

namespace Restaurant.Inventory.Dtos.SupplierDtos
{
    public class SupplierIngredientDto
    {
        public Guid IngredientId { get; set; }

        public string IngredientName { get; set; }

        public string IngredientCode { get; set; }

        public string BaseUnitCode { get; set; }

        public decimal CurrentStock { get; set; }

        public decimal UnitCost { get; set; }
    }
}
