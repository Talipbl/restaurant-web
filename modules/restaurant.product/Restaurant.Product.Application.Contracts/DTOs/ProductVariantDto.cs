using Restaurant.Products.Enums;
using System;
using Volo.Abp.Application.Dtos;

namespace Restaurant.Products.Dtos
{
    public class ProductVariantDto : EntityDto<Guid>
    {
        public Guid ProductId { get; set; }
        public string? Name { get; set; }
        public string Code { get; set; }
        public decimal Price { get; set; }
        public string Currency { get; set; }
        public string Unit { get; set; }

        public ProductStockMode StockMode { get; set; }
        public Guid? StockIngredientDefinitionId { get; set; }
        public string? StockIngredientDefinitionName { get; set; }
        public decimal? StockQuantity { get; set; }
        public string? StockUnitCode { get; set; }

        public bool IsActive { get; set; }
        public bool IsDefault { get; set; }
        public int DisplayOrder { get; set; }
        public Guid? DepartmentId { get; set; }

        public string? DepartmentName { get; set; }
    }
}
