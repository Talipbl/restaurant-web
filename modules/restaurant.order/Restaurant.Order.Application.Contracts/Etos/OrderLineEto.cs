using System;

namespace Restaurant.Order.Etos
{
    public class OrderLineEto
    {
        public Guid ProductId { get; set; }

        public decimal Quantity { get; set; }
    }
}
