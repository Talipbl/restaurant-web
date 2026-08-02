using System;
using System.Collections.Generic;

namespace Restaurant.Order.Etos
{
    /// <summary>
    /// Sipariş kapandığında (Status: Closed) yayınlanır. Diğer modüller (ör. Inventory) Order
    /// domain tiplerine bağımlı olmadan bu sözleşme üzerinden sipariş tamamlanma bilgisine erişir
    /// (bkz. REST-103).
    /// </summary>
    public class OrderCompletedEto
    {
        public Guid OrderId { get; set; }

        public Guid OrganizationUnitId { get; set; }

        public string OrderNumber { get; set; }

        public DateTime CompletedAt { get; set; }

        public List<OrderLineEto> Lines { get; set; }

        public OrderCompletedEto()
        {
            Lines = new List<OrderLineEto>();
        }
    }
}
