using System;

namespace Restaurant.Inventory.Dtos.IngredientDtos
{
    public class IngredientLookupDto
    {
        public Guid Id { get; set; }
        public Guid IngredientDefinitionId { get; set; }
        public string Name { get; set; }
        public string Code { get; set; }
        public string BaseUnitCode { get; set; }
        public decimal UnitCost { get; set; }
    }
}
