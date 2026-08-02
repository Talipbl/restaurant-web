using System;
using System.Collections.Generic;

namespace Restaurant.Order.Etos
{
    /// <summary>
    /// Sipariş iptal edildiğinde (Status: Cancelled) yayınlanır (bkz. OrderCompletedEto - aynı
    /// gerekçe). Lines, iptal anına kadar eklenmiş satırları taşır; daha önce hiç düşüm
    /// yapılmamışsa (ör. Open aşamasında iptal) handler no-op davranmalı (bkz. REST-137).
    /// </summary>
    public class OrderCancelledEto
    {
        public Guid OrderId { get; set; }

        public Guid OrganizationUnitId { get; set; }

        public string OrderNumber { get; set; }

        public DateTime CancelledAt { get; set; }

        public List<OrderLineEto> Lines { get; set; }

        public OrderCancelledEto()
        {
            Lines = new List<OrderLineEto>();
        }
    }
}
