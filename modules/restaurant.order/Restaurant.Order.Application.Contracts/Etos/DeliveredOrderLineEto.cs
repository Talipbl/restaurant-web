using System;

namespace Restaurant.Order.Etos
{
    /// <summary>Tek bir satırın doğrudan teslim edildiğindeki anlık görüntüsü (bkz. OrderLineDeliveredEto).</summary>
    public class DeliveredOrderLineEto
    {
        public int OrderLineId { get; set; }

        public Guid ProductId { get; set; }

        public decimal Quantity { get; set; }
    }
}
