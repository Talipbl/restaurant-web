using Restaurant.Products.Enums;
using System;
using System.Collections.Generic;
using Volo.Abp.Application.Dtos;

namespace Restaurant.Products.Dtos
{
    public class ProductDto : EntityDto<Guid>
    {
        /// <summary>
        /// Ürün listesi için EF'den Product ile birlikte yüklenen varyantlar. Products sayfası
        /// bu alanı kullanarak her satır için ayrı varyant isteği yapmaz.
        /// </summary>
        public List<ProductVariantDto> Variants { get; set; } = new();

        public string Name { get; set; }
        public string Code { get; set; }
        public string Description { get; set; }

        public Guid CategoryId { get; set; }
        public string CategoryName { get; set; } // Cross-module

        /// <summary>bkz. REST-203 - artık Product'ın kendi alanı değil, varsayılan (IsDefault) ProductVariant'tan okunur.</summary>
        public decimal Price { get; set; }
        public string Currency { get; set; }

        /// <summary>
        /// Maliyet artık şubeye özel (bkz. ProductOrganizationUnit); bu alan her zaman ilgili
        /// çağrının şube bağlamına (ambient current OU veya açıkça verilen organizationUnitId)
        /// göre doldurulur - tek bir "tenant geneli" maliyet yoktur.
        /// </summary>
        public decimal? Cost { get; set; }
        public string Unit { get; set; }

        // Calculated (Cost ile aynı şube bağlamına göre)
        public decimal? ProfitMargin { get; set; } // Percentage
        public decimal? ProfitAmount { get; set; }

        public string ImageUrl { get; set; }
        public bool IsAvailableInMenu { get; set; }
        public bool IsActive { get; set; }
        public int DisplayOrder { get; set; }

        /// <summary>bkz. REST-200 - satıldığında stoktan ne düşeceği.</summary>
        public ProductStockMode StockMode { get; set; }

        public Guid? StockIngredientDefinitionId { get; set; }

        /// <summary>Cross-module (Inventory) - StockIngredientDefinitionId doluysa tanımın adı.</summary>
        public string? StockIngredientDefinitionName { get; set; }

        public decimal? StockQuantity { get; set; }
        public string? StockUnitCode { get; set; }

        /// <summary>bkz. REST-181 - kategori varsayılanını geçersiz kılan ürün bazlı override. Boşsa null.</summary>
        public decimal? TaxRate { get; set; }

        /// <summary>bkz. REST-181 - TaxRate → ProductCategory.TaxRate → ProductSettings.DefaultTaxRatePercentage zincirinden çözümlenen, şu an fiilen geçerli olan KDV oranı (bkz. ProductManager.GetEffectiveTaxRateAsync).</summary>
        public decimal EffectiveTaxRate { get; set; }

        public DateTime CreationTime { get; set; }
    }
}
