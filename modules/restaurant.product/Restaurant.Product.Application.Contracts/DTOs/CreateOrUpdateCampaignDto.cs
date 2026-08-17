using Restaurant.Products.Enums;
using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;

namespace Restaurant.Products.Dtos
{
    /// <summary>
    /// bkz. REST-185 - OrganizationUnitIds/SalesChannels/ProductVariantIds/CategoryIds/MenuIds TAM
    /// liste olarak gönderilir; AppService Campaign.Set* metodlarının tam-replace mantığıyla uygular
    /// (CreateOrUpdateMenuDto İLE AYNI desen).
    /// </summary>
    public class CreateOrUpdateCampaignDto
    {
        [Required]
        public string Name { get; set; }

        [Required]
        public string Code { get; set; }

        /// <summary>Domain ctor varsayılanıyla (Percentage) AYNI olmalı - bkz. REST-184 DTO-varsayılan dersi.</summary>
        public int DiscountType { get; set; } = (int)CampaignDiscountType.Percentage;

        public decimal DiscountValue { get; set; }

        public TimeOnly? StartTime { get; set; }

        public TimeOnly? EndTime { get; set; }

        /// <summary>Domain ctor varsayılanıyla (All) AYNI olmalı - bkz. REST-184 DTO-varsayılan dersi.</summary>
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
