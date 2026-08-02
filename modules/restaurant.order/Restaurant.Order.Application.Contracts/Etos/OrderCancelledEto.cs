using System;

namespace Restaurant.Order.Etos
{
    /// <summary>
    /// Sipariş tümüyle iptal edildiğinde (Status: Cancelled) yayınlanır. Stok tarafındaki
    /// sonuçlar (fired satırların Zayi'ye çevrilmesi) ayrıca, satır başına birer
    /// OrderLineVoidedEto ile bildirilir (bkz. OrderManager.CancelOrderAsync) - bu event yalnızca
    /// sipariş seviyesinde bilgilendirme amaçlıdır (ör. ileride KDS/bildirim gibi başka
    /// abonelikler için).
    /// </summary>
    public class OrderCancelledEto
    {
        public Guid OrderId { get; set; }

        public Guid OrganizationUnitId { get; set; }

        public string OrderNumber { get; set; }

        public DateTime CancelledAt { get; set; }

        public OrderCancelledEto()
        {
            OrderNumber = string.Empty;
        }
    }
}
