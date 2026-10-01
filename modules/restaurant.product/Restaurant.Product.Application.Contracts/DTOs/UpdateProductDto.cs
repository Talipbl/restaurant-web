using Restaurant.Products.Enums;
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

        /// <summary>Ürün satıldığıda stoktan ne düşeceğini belirler.</summary>
        public ProductStockMode StockMode { get; set; }

        /// <summary>Yalnızca StockMode=DirectStockLink iken zorunlu.</summary>
        public Guid? StockIngredientDefinitionId { get; set; }

        /// <summary>Yalnızca StockMode=DirectStockLink iken zorunlu.</summary>
        [Range(0.0001, double.MaxValue)]
        public decimal? StockQuantity { get; set; }

        /// <summary>Yalnızca StockMode=DirectStockLink iken zorunlu.</summary>
        [StringLength(10)]
        public string? StockUnitCode { get; set; }

        [Range(0, 100)]
        public decimal? TaxRate { get; set; }
    }
}
