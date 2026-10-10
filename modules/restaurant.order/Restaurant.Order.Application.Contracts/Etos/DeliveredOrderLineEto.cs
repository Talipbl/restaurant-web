using System;
using System.Collections.Generic;

namespace Restaurant.Order.Etos
{
    /// <summary>Tek bir satırın doğrudan teslim edildiğindeki anlık görüntüsü (bkz. OrderLineDeliveredEto).</summary>
    public class DeliveredOrderLineEto
    {
        public int OrderLineId { get; set; }

        /// <summary>Satırın kutu ile bulutta aynı olan anahtarı; stok hareketi satırı bu anahtarla gösterir.</summary>
        public Guid OrderLineKey { get; set; }

        public Guid ProductVariantId { get; set; }

        public decimal Quantity { get; set; }

        /// <summary>ProductConsumptionResolver'ın reçete delta'sını uygulayabilmesi için.</summary>
        public List<Guid> SelectedModifierOptionIds { get; set; } = new();
    }
}
