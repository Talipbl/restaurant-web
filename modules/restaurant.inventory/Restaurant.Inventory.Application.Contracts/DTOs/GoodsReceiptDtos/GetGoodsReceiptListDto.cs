using System;
using Volo.Abp.Application.Dtos;

namespace Restaurant.Inventory.Dtos.GoodsReceiptDtos
{
    public class GetGoodsReceiptListDto : PagedAndSortedResultRequestDto
    {
        public Guid? PurchaseOrderId { get; set; }

        public DateTime? FromDate { get; set; }

        public DateTime? ToDate { get; set; }
    }
}
