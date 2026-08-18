using System;
using System.Collections.Generic;

namespace Restaurant.Order.Etos
{
    /// <summary>Tek bir satırın mutfağa gönderildiğindeki anlık görüntüsü (bkz. OrderLineFiredEto).</summary>
    public class FiredOrderLineEto
    {
        public int OrderLineId { get; set; }

        public Guid ProductVariantId { get; set; }

        public decimal Quantity { get; set; }

        /// <summary>bkz. REST-183 - ProductConsumptionResolver'ın reçete delta'sını uygulayabilmesi için.</summary>
        public List<Guid> SelectedModifierOptionIds { get; set; } = new();
    }
}
