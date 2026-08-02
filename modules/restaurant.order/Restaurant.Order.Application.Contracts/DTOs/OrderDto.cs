using System;
using System.Collections.Generic;
using Volo.Abp.Application.Dtos;

namespace Restaurant.Order.Dtos
{
    public class OrderDto : EntityDto<Guid>
    {
        public string OrderNumber { get; set; }

        public decimal TotalAmount { get; set; }

        /// <summary>
        /// OrderStatus enum değeri (Open=1, Preparing=2, Delivered=3, Closed=4, Cancelled=5).
        /// </summary>
        public int Status { get; set; }

        /// <summary>ServiceType enum değeri (DineIn=1, Takeaway=2, PickUp=3).</summary>
        public int ServiceType { get; set; }

        public Guid? TableId { get; set; }

        public Guid OrganizationUnitId { get; set; }

        public List<OrderLineDto> Lines { get; set; }

        public List<PaymentDto> Payments { get; set; }

        public DateTime CreationTime { get; set; }
    }
}
