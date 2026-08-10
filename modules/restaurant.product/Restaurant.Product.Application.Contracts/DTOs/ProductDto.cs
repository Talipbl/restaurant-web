using Restaurant.Products.Enums;
using System;
using Volo.Abp.Application.Dtos;

namespace Restaurant.Products.Dtos
{
    public class ProductDto : EntityDto<Guid>
    {
        public string Name { get; set; }
        public string Code { get; set; }
        public string Description { get; set; }

        public Guid CategoryId { get; set; }
        public string CategoryName { get; set; } // Cross-module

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

        public DateTime CreationTime { get; set; }
    }
}
