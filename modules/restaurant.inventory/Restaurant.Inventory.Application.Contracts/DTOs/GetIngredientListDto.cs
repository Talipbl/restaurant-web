using Volo.Abp.Application.Dtos;

namespace Restaurant.Inventory.DTOs
{
    public class GetIngredientListDto : PagedAndSortedResultRequestDto
    {
        public bool? IsActive { get; set; }
        public bool? IsBelowReorderPoint { get; set; }
        public string Filter { get; set; }
    }
}
