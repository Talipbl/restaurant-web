using Volo.Abp.Application.Dtos;

namespace Restaurant.Inventory.Dtos.IngredientDtos
{
    public class GetIngredientListDto : PagedAndSortedResultRequestDto
    {
        public bool? IsActive { get; set; }
        public bool? IsBelowReorderPoint { get; set; }
        public System.Guid? PreferredSupplierId { get; set; }
        public string Filter { get; set; }
    }
}
