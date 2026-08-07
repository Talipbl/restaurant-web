using System;
using Volo.Abp.Application.Dtos;

namespace Restaurant.Inventory.Dtos.StockCountDtos
{
    public class GetStockCountListDto : PagedAndSortedResultRequestDto
    {
        public int? Status { get; set; }

        public DateTime? FromDate { get; set; }

        public DateTime? ToDate { get; set; }
    }
}
