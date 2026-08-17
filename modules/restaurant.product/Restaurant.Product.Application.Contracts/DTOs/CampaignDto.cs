using System;
using System.Collections.Generic;
using Volo.Abp.Application.Dtos;

namespace Restaurant.Products.Dtos
{
    /// <summary>bkz. REST-185 - zaman/gün/tarih-aralığı/ürün/varyant/kategori/menü/şube/kanal bazlı indirim kampanyası.</summary>
    public class CampaignDto : EntityDto<Guid>
    {
        public string Name { get; set; }

        public string Code { get; set; }

        /// <summary>Restaurant.Products.Enums.CampaignDiscountType - Contracts katmanında int.</summary>
        public int DiscountType { get; set; }

        public decimal DiscountValue { get; set; }

        public TimeOnly? StartTime { get; set; }

        public TimeOnly? EndTime { get; set; }

        /// <summary>Restaurant.Products.Enums.MenuDaysOfWeek [Flags] bitmask - Contracts katmanında int.</summary>
        public int ApplicableDays { get; set; }

        public DateTime? ValidFrom { get; set; }

        public DateTime? ValidTo { get; set; }

        public bool IsActive { get; set; }

        public int DisplayOrder { get; set; }

        public List<Guid> OrganizationUnitIds { get; set; } = new();

        /// <summary>Restaurant.Shared.Enums.SalesChannel değerleri - Contracts katmanında int.</summary>
        public List<int> SalesChannels { get; set; } = new();

        public List<Guid> ProductVariantIds { get; set; } = new();

        public List<Guid> CategoryIds { get; set; } = new();

        public List<Guid> MenuIds { get; set; } = new();
    }
}
