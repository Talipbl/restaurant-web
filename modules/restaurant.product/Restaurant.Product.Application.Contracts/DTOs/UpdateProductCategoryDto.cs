using System;
using System.ComponentModel.DataAnnotations;

namespace Restaurant.Products.Dtos
{
    public class UpdateProductCategoryDto
    {
        [Required]
        [StringLength(100)]
        public string Name { get; set; }

        [StringLength(500)]
        public string Description { get; set; }

        public Guid? ParentCategoryId { get; set; }

        [StringLength(500)]
        public string IconUrl { get; set; }

        [StringLength(20)]
        public string ColorCode { get; set; }

        public int DisplayOrder { get; set; }

        /// <summary>bkz. REST-181 - boşsa ProductSettings.DefaultTaxRatePercentage kullanılır.</summary>
        [Range(0, 100)]
        public decimal? TaxRate { get; set; }
    }
}
