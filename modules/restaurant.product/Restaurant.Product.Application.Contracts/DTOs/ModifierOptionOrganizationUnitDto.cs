using System;
using System.ComponentModel.DataAnnotations;
using Volo.Abp.Application.Dtos;

namespace Restaurant.Products.Dtos
{
    /// <summary>bkz. REST-183b - bir ModifierOption'ın belirli bir şubedeki satış uygunluğu + fiyatı.</summary>
    public class ModifierOptionOrganizationUnitDto : EntityDto<Guid>
    {
        public Guid ModifierOptionId { get; set; }

        public Guid OrganizationUnitId { get; set; }

        public string OrganizationUnitName { get; set; }

        public bool IsAvailableForSale { get; set; }

        public decimal ExtraCharge { get; set; }
    }

    /// <summary>Upsert girdisi - aynı OrganizationUnitId ile ikinci çağrı var olan satırı günceller.</summary>
    public class SetModifierOptionBranchSettingDto
    {
        [Required]
        public Guid OrganizationUnitId { get; set; }

        public bool IsAvailableForSale { get; set; }

        [Range(0, double.MaxValue)]
        public decimal ExtraCharge { get; set; }
    }
}
