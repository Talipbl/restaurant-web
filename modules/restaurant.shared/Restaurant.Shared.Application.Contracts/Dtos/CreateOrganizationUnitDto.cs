using Restaurant.Shared.Constants;
using System;
using System.ComponentModel.DataAnnotations;

namespace Restaurant.Shared.Dtos
{
    public class CreateOrganizationUnitDto
    {
        [Required]
        [StringLength(OrganizationConsts.MaxDisplayNameLength)]
        public string DisplayName { get; set; } = string.Empty;

        public Guid? ParentId { get; set; } = Guid.Empty;
    }
}
