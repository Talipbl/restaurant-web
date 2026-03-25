using System;
using Volo.Abp.Application.Dtos;

namespace Restaurant.Products.Dtos
{
    public class ProductDto : EntityDto<Guid>
    {
        public Guid OrganizationUnitId { get; set; }
        public string Name { get; set; }
        public string Code { get; set; }
        public string Description { get; set; }

        public Guid CategoryId { get; set; }
        public string CategoryName { get; set; } // Cross-module

        public decimal Price { get; set; }
        public string Currency { get; set; }
        public decimal? Cost { get; set; }
        public string Unit { get; set; }

        // Calculated
        public decimal? ProfitMargin { get; set; } // Percentage
        public decimal? ProfitAmount { get; set; }

        public string ImageUrl { get; set; }
        public bool IsAvailableInMenu { get; set; }
        public bool IsActive { get; set; }
        public int DisplayOrder { get; set; }

        public DateTime CreationTime { get; set; }
    }
}
