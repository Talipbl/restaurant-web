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

        /// <summary>
        /// SalesChannel enum değeri (InStore=1, Phone=2, OnlinePlatform=3) - bkz. REST-180.
        /// Sipariş oluşturulduktan SONRA değiştirilemez (satır fiyatları buna göre donuyor).
        /// </summary>
        [Required]
        public int SalesChannel { get; set; }
    }
}
