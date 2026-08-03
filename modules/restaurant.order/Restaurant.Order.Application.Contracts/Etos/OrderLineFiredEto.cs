using System;
using System.Collections.Generic;

namespace Restaurant.Order.Etos
{
    /// <summary>
    /// Bir veya daha fazla sipariş satırı mutfağa gönderildiğinde (Yeni -> Mutfakta) yayınlanır
    /// (bkz. REST-104/130/192). Toplu gönderimde TEK event, ÇOK satır taşır. Diğer modüllerin
    /// Order domain tiplerine bağımlı olmaması için Contracts katmanında tanımlanır.
    /// </summary>
    public class OrderLineFiredEto
    {
        public Guid OrderId { get; set; }

        public string OrderNumber { get; set; }

        public Guid OrganizationUnitId { get; set; }

        public DateTime FiredAt { get; set; }

        public List<FiredOrderLineEto> Lines { get; set; }

        public OrderLineFiredEto()
        {
            OrderNumber = string.Empty;
            Lines = new List<FiredOrderLineEto>();
        }
    }
}
