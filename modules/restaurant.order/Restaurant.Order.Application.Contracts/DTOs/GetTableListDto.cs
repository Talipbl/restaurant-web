using Volo.Abp.Application.Dtos;

namespace Restaurant.Order.DTOs
{
    public class GetTableListDto : PagedAndSortedResultRequestDto
    {
        /// <summary>Masa numarasında arama.</summary>
        public string? Filter { get; set; }

        public bool? IsOccupied { get; set; }
    }
}
