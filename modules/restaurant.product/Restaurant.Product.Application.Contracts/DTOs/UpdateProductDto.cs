using System;
using System.ComponentModel.DataAnnotations;

namespace Restaurant.Products.Dtos
{
    public class UpdateProductDto
    {
        [Required]
        [StringLength(200)]
        public string Name { get; set; }

        [StringLength(2000)]
        public string Description { get; set; }

        [Required]
        public Guid CategoryId { get; set; }

        [Required]
        [Range(0, double.MaxValue)]
        public decimal Price { get; set; }

        [StringLength(20)]
        public string Unit { get; set; }

        [StringLength(500)]
        public string ImageUrl { get; set; }

        public bool IsAvailableInMenu { get; set; }

        public int DisplayOrder { get; set; }
    }
}
