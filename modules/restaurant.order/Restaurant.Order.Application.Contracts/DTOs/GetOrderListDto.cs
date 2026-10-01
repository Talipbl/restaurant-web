using System;
using Volo.Abp.Application.Dtos;

namespace Restaurant.Order.Dtos
{
    public class GetOrderListDto : PagedAndSortedResultRequestDto
    {
        /// <summary>OrderStatus enum değeri.</summary>
        public int? Status { get; set; }

        /// <summary>ServiceType enum değeri (DineIn=1, Takeaway=2, PickUp=3).</summary>
        public int? ServiceType { get; set; }

        /// <summary>Sipariş numarasında arama.</summary>
        public string? Filter { get; set; }

        /// <summary>Oluşturulma tarihi bu tarihten (dahil) itibaren.</summary>
        public DateTime? FromDate { get; set; }

        /// <summary>Oluşturulma tarihi bu tarihe (dahil) kadar.</summary>
        public DateTime? ToDate { get; set; }
    }
}
