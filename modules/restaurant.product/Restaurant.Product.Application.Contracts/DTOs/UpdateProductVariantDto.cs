using Restaurant.Products.Enums;
using System;
using System.ComponentModel.DataAnnotations;

namespace Restaurant.Products.Dtos
{
    /// <summary>bkz. REST-182 - Code hariç (Product.Code'un Edit modalında düzenlenemez olmasıyla aynı desen).</summary>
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

        /// <summary>bkz. REST-200 - satıldığında stoktan ne düşeceği.</summary>
        public ProductStockMode StockMode { get; set; }

        /// <summary>Yalnızca StockMode=DirectStockLink iken zorunlu.</summary>
        public Guid? StockIngredientDefinitionId { get; set; }

        /// <summary>Yalnızca StockMode=DirectStockLink iken zorunlu.</summary>
        [Range(0.0001, double.MaxValue)]
        public decimal? StockQuantity { get; set; }

        /// <summary>Yalnızca StockMode=DirectStockLink iken zorunlu.</summary>
        [StringLength(10)]
        public string? StockUnitCode { get; set; }

        /// <summary>bkz. REST-218 - gelir merkezi. Null = atanmamış (mevcut atama varsa kaldırılır).</summary>
        public Guid? DepartmentId { get; set; }
    }
}
