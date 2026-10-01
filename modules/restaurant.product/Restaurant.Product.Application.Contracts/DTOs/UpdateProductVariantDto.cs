using Restaurant.Products.Enums;
using System;
using System.ComponentModel.DataAnnotations;

namespace Restaurant.Products.Dtos
{
    public class UpdateProductVariantDto
    {
        [StringLength(200)]
        public string? Name { get; set; }

        [Required]
        [Range(0, double.MaxValue)]
        public decimal Price { get; set; }

        [StringLength(20)]
        public string Unit { get; set; }

        public int DisplayOrder { get; set; }

        public ProductStockMode StockMode { get; set; }

        public Guid? StockIngredientDefinitionId { get; set; }

        [Range(0.0001, double.MaxValue)]
        public decimal? StockQuantity { get; set; }

        [StringLength(10)]
        public string? StockUnitCode { get; set; }

        public Guid? DepartmentId { get; set; }
    }
}
