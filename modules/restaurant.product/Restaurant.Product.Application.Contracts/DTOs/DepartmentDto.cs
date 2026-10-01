using System;
using Volo.Abp.Application.Dtos;

namespace Restaurant.Products.Dtos
{
    public class DepartmentDto : EntityDto<Guid>
    {
        public Guid OrganizationUnitId { get; set; }

        public string Name { get; set; } = string.Empty;

        public bool IsActive { get; set; }

        public int DisplayOrder { get; set; }

        /// <summary>Bu departmana atanmış ürün varyantlarının sayısıdır.</summary>
        public int AssignedVariantCount { get; set; }
    }
}
