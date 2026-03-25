using System;
using System.ComponentModel.DataAnnotations;

namespace Restaurant.Shared.Samples.Dtos
{
    public class SetCurrentOrganizationUnitDto
    {
        [Required]
        public Guid OrganizationUnitId { get; set; }
    }
}
