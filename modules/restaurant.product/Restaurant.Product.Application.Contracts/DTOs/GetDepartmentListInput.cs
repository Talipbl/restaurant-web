using Volo.Abp.Application.Dtos;

namespace Restaurant.Products.Dtos
{
    public class GetDepartmentListInput : PagedAndSortedResultRequestDto
    {
        public bool? IsActive { get; set; }

        public string? Filter { get; set; }
    }
}
