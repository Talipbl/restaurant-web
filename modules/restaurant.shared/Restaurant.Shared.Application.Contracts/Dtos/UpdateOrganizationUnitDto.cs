using Restaurant.Shared.Constants;
using System.ComponentModel.DataAnnotations;

namespace Restaurant.Shared.Dtos
{
    public class UpdateOrganizationUnitDto
    {
        [Required]
        [StringLength(OrganizationConsts.MaxDisplayNameLength)]
        public string DisplayName { get; set; } = string.Empty;
    }
}
