using System;

namespace Restaurant.Order.Etos
{
    /// <summary>Tek bir satırın mutfağa gönderildiğindeki anlık görüntüsü (bkz. OrderLineFiredEto).</summary>
    public class FiredOrderLineEto
    {
        public int OrderLineId { get; set; }

        public Guid ProductId { get; set; }

        public decimal Quantity { get; set; }
    }
}
