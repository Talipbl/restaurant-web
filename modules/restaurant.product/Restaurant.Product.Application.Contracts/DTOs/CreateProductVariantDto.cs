using Restaurant.Products.Enums;
using System;
using System.ComponentModel.DataAnnotations;

namespace Restaurant.Products.Dtos
{
    /// <summary>bkz. REST-182 - var olan bir ürüne EK (varsayılan olmayan) bir varyant eklemek için.</summary>
    public class CreateProductVariantDto
    {
        [StringLength(200)]
        public string? Name { get; set; }

        [Required]
        [StringLength(50)]
        public string Code { get; set; }

        [Required]
        [Range(0, double.MaxValue)]
        public decimal Price { get; set; }

        [StringLength(20)]
        public string Unit { get; set; } = "pcs";

        /// <summary>Belirtilmezse ProductSettings.DefaultCurrency ayarından alınır.</summary>
        [StringLength(3)]
        public string? Currency { get; set; }

        public int DisplayOrder { get; set; } = 0;

        /// <summary>bkz. REST-200 - satıldığında stoktan ne düşeceği. Varsayılan Recipe (mevcut davranış).</summary>
        public ProductStockMode StockMode { get; set; } = ProductStockMode.Recipe;

        /// <summary>Yalnızca StockMode=DirectStockLink iken zorunlu.</summary>
        public Guid? StockIngredientDefinitionId { get; set; }

        /// <summary>Yalnızca StockMode=DirectStockLink iken zorunlu.</summary>
        [Range(0.0001, double.MaxValue)]
        public decimal? StockQuantity { get; set; }

        /// <summary>Yalnızca StockMode=DirectStockLink iken zorunlu.</summary>
        [StringLength(10)]
        public string? StockUnitCode { get; set; }

        /// <summary>bkz. REST-218 - gelir merkezi. Boş bırakılırsa varyant "atanmamış" kalır.</summary>
        public Guid? DepartmentId { get; set; }
    }
}
