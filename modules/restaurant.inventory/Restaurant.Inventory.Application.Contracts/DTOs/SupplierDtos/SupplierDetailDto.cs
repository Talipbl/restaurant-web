using System.Collections.Generic;

namespace Restaurant.Inventory.DTOs.SupplierDtos
{
    public class SupplierDetailDto : SupplierDto
    {
        public List<SupplierIngredientDto> Ingredients { get; set; }
    }
}
