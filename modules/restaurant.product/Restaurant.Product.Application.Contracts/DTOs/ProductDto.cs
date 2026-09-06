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

        /// <summary>Varsayılan ürün varyantından okunur.</summary>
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

        /// <summary>Ürün satıldığıda stoktan ne düşeceğini belirler.</summary>
        public ProductStockMode StockMode { get; set; }

        public Guid? StockIngredientDefinitionId { get; set; }
        public string? StockIngredientDefinitionName { get; set; }

        public decimal? StockQuantity { get; set; }
        public string? StockUnitCode { get; set; }
        public decimal? TaxRate { get; set; }

        /// <summary>
        /// Fiilen uygulanan vergi oranı. Örneğin, ürünün TaxRate'i %18, ancak şube için geçerli olan vergi muafiyeti nedeniyle fiilen %0 uygulanıyorsa, bu alan %0 olur.
        /// </summary>
        public decimal EffectiveTaxRate { get; set; }

        public DateTime CreationTime { get; set; }
    }
}
