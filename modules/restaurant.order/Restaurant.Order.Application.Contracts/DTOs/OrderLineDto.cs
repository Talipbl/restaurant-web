using System;

namespace Restaurant.Order.Dtos
{
    public class OrderLineDto
    {
        public int Id { get; set; }

        public Guid ProductId { get; set; }

        public decimal Quantity { get; set; }

        public decimal UnitPrice { get; set; }

        /// <summary>
        /// Satış anında donmuş birim maliyet - hesaplanmamışsa null (0 ile karıştırılmamalı).
        /// </summary>
        public decimal? UnitCost { get; set; }

        public decimal LineTotal { get; set; }
    }
}
