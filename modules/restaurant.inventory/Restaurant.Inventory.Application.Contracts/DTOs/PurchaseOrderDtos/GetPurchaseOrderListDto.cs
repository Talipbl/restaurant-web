using System;
using Volo.Abp.Application.Dtos;

namespace Restaurant.Inventory.Dtos.PurchaseOrderDtos
{
    public class GetPurchaseOrderListDto : PagedAndSortedResultRequestDto
    {
        public Guid? SupplierId { get; set; }

        public int? Status { get; set; }

        /// <summary>Sipariş numarasında serbest arama.</summary>
        public string? Filter { get; set; }

        public DateTime? FromDate { get; set; }

        public DateTime? ToDate { get; set; }
    }
}
