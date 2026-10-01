using Restaurant.Products.Enums;
using System;
using System.Collections.Generic;
using Volo.Abp.Application.Dtos;

namespace Restaurant.Products.Dtos
{
    public class MenuDto : EntityDto<Guid>
    {
        public string Name { get; set; }

        public string Code { get; set; }

        public TimeOnly? StartTime { get; set; }

        public TimeOnly? EndTime { get; set; }

        /// <summary>bkz. <see cref="MenuDaysOfWeek"/></summary>
        public int ApplicableDays { get; set; }

        public bool IsActive { get; set; }

        public int DisplayOrder { get; set; }

        public List<Guid> OrganizationUnitIds { get; set; } = new();

        public List<int> SalesChannels { get; set; } = new();

        public List<MenuItemDto> Items { get; set; } = new();
    }

    public class MenuItemDto
    {
        public Guid ProductVariantId { get; set; }

        public string ProductVariantName { get; set; }

        public int DisplayOrder { get; set; }
    }
}
