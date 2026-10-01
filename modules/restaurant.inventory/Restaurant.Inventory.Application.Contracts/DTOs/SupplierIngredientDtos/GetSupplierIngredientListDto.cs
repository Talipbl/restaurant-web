using System;
using Volo.Abp.Application.Dtos;

namespace Restaurant.Inventory.Dtos.SupplierIngredientDtos
{
    public class GetSupplierIngredientListDto : PagedAndSortedResultRequestDto
    {
        public Guid? SupplierId { get; set; }

        public Guid? IngredientDefinitionId { get; set; }

        public bool? IsActive { get; set; }
    }
}
