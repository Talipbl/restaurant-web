using Restaurant.Products.Enums;
using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;

namespace Restaurant.Products.Dtos
{
    public class CreateOrUpdateMenuDto
    {
        [Required]
        public string Name { get; set; }

        [Required]
        public string Code { get; set; }

        public TimeOnly? StartTime { get; set; }

        public TimeOnly? EndTime { get; set; }

        public int ApplicableDays { get; set; } = (int)MenuDaysOfWeek.All;

        public int DisplayOrder { get; set; }

        /// <summary>Boş = tenant geneli (tüm şubelerde geçerli).</summary>
        public List<Guid> OrganizationUnitIds { get; set; } = new();

        /// <summary>bkz. <see cref="Restaurant.Shared.Enums.SalesChannel"/> değerleri. Boş = tüm kanallarda geçerli.</summary>
        public List<int> SalesChannels { get; set; } = new();

        public List<Guid> ProductVariantIds { get; set; } = new();
    }
}
