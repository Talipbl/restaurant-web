using Volo.Abp.Application.Dtos;

namespace Restaurant.Order.DTOs
{
    public class GetOrderListDto : PagedAndSortedResultRequestDto
    {
        /// <summary>OrderStatus enum değeri.</summary>
        public int? Status { get; set; }

        /// <summary>Sipariş numarasında arama.</summary>
        public string? Filter { get; set; }
    }
}
