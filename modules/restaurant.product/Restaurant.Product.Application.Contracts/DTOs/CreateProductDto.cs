using Restaurant.Products.Enums;
using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;

namespace Restaurant.Products.Dtos
{
    public class CreateProductDto
    {
        [Required]
        [StringLength(200)]
        public string Name { get; set; }

        [Required]
        [StringLength(50)]
        public string Code { get; set; }

        [StringLength(2000)]
        public string Description { get; set; }

        [Required]
        public Guid CategoryId { get; set; }

        [Required]
        [Range(0, double.MaxValue)]
        public decimal Price { get; set; }

        [StringLength(20)]
        public string Unit { get; set; } = "pcs";

        /// <summary>
        /// Belirtilmezse ProductSettings.DefaultCurrency ayarından alınır.
        /// </summary>
        [StringLength(3)]
        public string? Currency { get; set; }

        [StringLength(500)]
        public string ImageUrl { get; set; }

        public bool IsAvailableInMenu { get; set; } = true;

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

        /// <summary>
        /// Ürünün oluşturulurken satışa açılacağı şubeler. Boş bırakılırsa yalnızca
        /// o anki (current) şubede açılır.
        /// </summary>
        public List<Guid> OrganizationUnitIds { get; set; } = new();

        /// <summary>bkz. REST-181 - kategori varsayılanını geçersiz kılar. Boşsa ProductCategory.TaxRate, o da boşsa ProductSettings.DefaultTaxRatePercentage kullanılır.</summary>
        [Range(0, 100)]
        public decimal? TaxRate { get; set; }
    }
}
