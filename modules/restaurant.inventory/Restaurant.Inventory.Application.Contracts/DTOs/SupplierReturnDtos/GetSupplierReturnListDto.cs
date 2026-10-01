using System;
using Volo.Abp.Application.Dtos;

namespace Restaurant.Inventory.Dtos.SupplierReturnDtos
{
    public class GetSupplierReturnListDto : PagedAndSortedResultRequestDto
    {
        public Guid? GoodsReceiptId { get; set; }

        public Guid? SupplierId { get; set; }

        public DateTime? FromDate { get; set; }

        public DateTime? ToDate { get; set; }
    }
}
