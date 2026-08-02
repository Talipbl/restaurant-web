using System.Collections.Generic;

namespace Restaurant.Inventory.Dtos.SupplierDtos
{
    public class SupplierDetailDto : SupplierDto
    {
        public List<SupplierIngredientDto> Ingredients { get; set; }
    }
}
