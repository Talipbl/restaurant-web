using System;
using System.ComponentModel.DataAnnotations;

namespace Restaurant.Order.Dtos
{
    public class CreateOrderDto
    {
        /// <summary>ServiceType enum değeri (DineIn=1, Takeaway=2, PickUp=3).</summary>
        [Required]
        public int ServiceType { get; set; }

        /// <summary>Yalnızca ServiceType=DineIn iken zorunlu.</summary>
        public Guid? TableId { get; set; }
    }
}
