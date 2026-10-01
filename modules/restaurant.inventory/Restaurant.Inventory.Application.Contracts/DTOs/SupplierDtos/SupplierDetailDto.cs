using System.Collections.Generic;
using Restaurant.Inventory.Dtos.SupplierIngredientDtos;

namespace Restaurant.Inventory.Dtos.SupplierDtos
{
    public class SupplierDetailDto : SupplierDto
    {
        /// <summary>
        /// Bu tedarikçinin verdiği malzeme fiyatları (bkz. SupplierIngredientAppService).
        /// </summary>
        public List<SupplierIngredientDto> Ingredients { get; set; }
    }
}
