using System;
using System.ComponentModel.DataAnnotations;

namespace Restaurant.Order.DTOs
{
    public class AddOrderLineDto
    {
        [Required]
        public Guid ProductId { get; set; }

        [Required]
        [Range(0.0001, double.MaxValue)]
        public decimal Quantity { get; set; }

        [Required]
        [Range(0, double.MaxValue)]
        public decimal UnitPrice { get; set; }
    }
}
