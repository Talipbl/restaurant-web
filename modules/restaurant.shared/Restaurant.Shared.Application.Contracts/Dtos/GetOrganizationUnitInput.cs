using Volo.Abp.Application.Dtos;

namespace Restaurant.Shared.Dtos
{
    public class GetOrganizationUnitInput : PagedAndSortedResultRequestDto
    {
        public string? Filter { get; set; }
    }
}
