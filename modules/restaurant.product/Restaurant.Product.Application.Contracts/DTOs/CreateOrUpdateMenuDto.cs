using Restaurant.Products.Enums;
using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;

namespace Restaurant.Products.Dtos
{
    /// <summary>
    /// bkz. REST-184 - OrganizationUnitIds/SalesChannels/ProductVariantIds TAM liste olarak gönderilir;
    /// AppService Recipe.SetOrganizationUnits İLE AYNI tam-replace mantığıyla uygular (ModifierGroup.
    /// Options'daki KADAR karmaşık değil - hiçbirinin Quantity gibi korunması gereken ek durumu yok,
    /// sadece varlık/yokluk).
    /// </summary>
    public class CreateOrUpdateMenuDto
    {
        [Required]
        public string Name { get; set; }

        [Required]
        public string Code { get; set; }

        public TimeOnly? StartTime { get; set; }

        public TimeOnly? EndTime { get; set; }

        /// <summary>Restaurant.Products.Enums.MenuDaysOfWeek [Flags] bitmask. Varsayılan All - belirtilmezse menü tüm günler geçerli sayılır (Menu ctor'unun kendi varsayılanıyla AYNI).</summary>
        public int ApplicableDays { get; set; } = (int)MenuDaysOfWeek.All;

        public int DisplayOrder { get; set; }

        /// <summary>Boş = tenant geneli (tüm şubelerde geçerli).</summary>
        public List<Guid> OrganizationUnitIds { get; set; } = new();

        /// <summary>Restaurant.Shared.Enums.SalesChannel değerleri. Boş = tüm kanallarda geçerli.</summary>
        public List<int> SalesChannels { get; set; } = new();

        public List<Guid> ProductVariantIds { get; set; } = new();
    }
}
