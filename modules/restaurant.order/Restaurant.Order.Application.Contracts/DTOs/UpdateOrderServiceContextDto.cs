using System;
using System.ComponentModel.DataAnnotations;

namespace Restaurant.Order.Dtos
{
    /// <summary>Open order service type and (for dine-in) table assignment update.</summary>
    public class UpdateOrderServiceContextDto
    {
        [Required]
        public int ServiceType { get; set; }

        /// <summary>Required only when ServiceType is DineIn.</summary>
        public Guid? TableId { get; set; }
    }
}
