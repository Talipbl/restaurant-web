using System;
using Volo.Abp.Application.Dtos;

namespace Restaurant.Inventory.Dtos.StockTransferDtos
{
    public class GetStockTransferListDto : PagedAndSortedResultRequestDto
    {
        public int? Status { get; set; }

        public DateTime? FromDate { get; set; }

        public DateTime? ToDate { get; set; }

        public override string? Sorting { get => base.Sorting; set => base.Sorting = value.ToCamelCase(); }
    }
}
