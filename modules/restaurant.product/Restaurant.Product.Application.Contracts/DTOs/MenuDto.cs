using System;
using System.Collections.Generic;
using Volo.Abp.Application.Dtos;

namespace Restaurant.Products.Dtos
{
    /// <summary>bkz. REST-184 - zaman/gün/şube/kanal bazlı ürün gruplandırması, paylaşılan master data.</summary>
    public class MenuDto : EntityDto<Guid>
    {
        public string Name { get; set; }

        public string Code { get; set; }

        public TimeOnly? StartTime { get; set; }

        public TimeOnly? EndTime { get; set; }

        /// <summary>Restaurant.Products.Enums.MenuDaysOfWeek [Flags] bitmask - Contracts katmanında int.</summary>
        public int ApplicableDays { get; set; }

        public bool IsActive { get; set; }

        public int DisplayOrder { get; set; }

        public List<Guid> OrganizationUnitIds { get; set; } = new();

        /// <summary>Restaurant.Shared.Enums.SalesChannel değerleri - Contracts katmanında int (ModifierGroupDto.SelectionType İLE AYNI desen).</summary>
        public List<int> SalesChannels { get; set; } = new();

        public List<MenuItemDto> Items { get; set; } = new();
    }

    public class MenuItemDto
    {
        public Guid ProductVariantId { get; set; }

        /// <summary>Cross-module gösterim için (bkz. IProductsAppService.GetLookupAsync - ProductLookupDto.Name).</summary>
        public string ProductVariantName { get; set; }

        public int DisplayOrder { get; set; }
    }
}
