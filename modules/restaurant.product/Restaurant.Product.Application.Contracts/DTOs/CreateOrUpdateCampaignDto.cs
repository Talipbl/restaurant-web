using Restaurant.Products.Enums;
using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;

namespace Restaurant.Products.Dtos
{
    public class CreateOrUpdateCampaignDto
    {
        [Required]
        public string Name { get; set; }

        [Required]
        public string Code { get; set; }

        public int DiscountType { get; set; } = (int)CampaignDiscountType.Percentage;

        public decimal DiscountValue { get; set; }

        public TimeOnly? StartTime { get; set; }

        public TimeOnly? EndTime { get; set; }

        /// <summary>
        /// Hangi günlerde geçerli olacağı. Boş = tüm günler geçerli.
        /// </summary>
        public int ApplicableDays { get; set; } = (int)MenuDaysOfWeek.All;

        public DateTime? ValidFrom { get; set; }

        public DateTime? ValidTo { get; set; }

        public int DisplayOrder { get; set; }

        /// <summary>Boş = tenant geneli (tüm şubelerde geçerli).</summary>
        public List<Guid> OrganizationUnitIds { get; set; } = new();

        /// <summary>Restaurant.Shared.Enums.SalesChannel değerleri. Boş = tüm kanallarda geçerli.</summary>
        public List<int> SalesChannels { get; set; } = new();

        /// <summary>ProductVariants/CategoryIds/MenuIds üçü de boşsa kampanya tüm ürünlere uygulanır.</summary>
        public List<Guid> ProductVariantIds { get; set; } = new();

        public List<Guid> CategoryIds { get; set; } = new();

        public List<Guid> MenuIds { get; set; } = new();
    }
}
