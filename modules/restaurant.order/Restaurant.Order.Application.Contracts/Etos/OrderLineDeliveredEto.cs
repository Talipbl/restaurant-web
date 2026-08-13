using System;
using System.Collections.Generic;

namespace Restaurant.Order.Etos
{
    /// <summary>
    /// Bir veya daha fazla sipariş satırı mutfak atlanarak doğrudan Teslim'e geçtiğinde yayınlanır
    /// (Yeni -> Teslim, bkz. REST-200/201 - "kolayı mutfağa gönderemem"). OrderLineFiredEto ile AYNI
    /// şekli taşır (bkz. o sınıfın dokümanı) - Inventory tarafında aynı tüketim mantığı
    /// (ProductConsumptionResolver) her iki event için de ortak bir serviste (bkz.
    /// OrderLineStockConsumptionService) çalışır.
    /// </summary>
    public class OrderLineDeliveredEto
    {
        public Guid OrderId { get; set; }

        public string OrderNumber { get; set; }

        public Guid OrganizationUnitId { get; set; }

        public DateTime DeliveredAt { get; set; }

        public List<DeliveredOrderLineEto> Lines { get; set; }

        public OrderLineDeliveredEto()
        {
            OrderNumber = string.Empty;
            Lines = new List<DeliveredOrderLineEto>();
        }
    }
}
