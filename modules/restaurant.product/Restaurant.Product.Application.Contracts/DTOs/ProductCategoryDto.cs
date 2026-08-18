using System;
using Volo.Abp.Application.Dtos;

namespace Restaurant.Products.Dtos
{
    public class ProductCategoryDto : EntityDto<Guid>
    {
        public string Name { get; set; }
        public string Code { get; set; }
        public string Description { get; set; }
        public Guid? ParentCategoryId { get; set; }
        public string ParentCategoryName { get; set; }
        public string IconUrl { get; set; }
        public string ColorCode { get; set; }
        public bool IsActive { get; set; }
        public int DisplayOrder { get; set; }

        /// <summary>bkz. REST-181 - boşsa ProductSettings.DefaultTaxRatePercentage kullanılır.</summary>
        public decimal? TaxRate { get; set; }

        public DateTime CreationTime { get; set; }
    }
}
