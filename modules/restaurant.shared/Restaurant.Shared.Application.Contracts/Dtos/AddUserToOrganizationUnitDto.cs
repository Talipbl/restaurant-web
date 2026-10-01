using System;
using System.ComponentModel.DataAnnotations;

namespace Restaurant.Shared.Samples.Dtos
{
    public class AddUserToOrganizationUnitDto
    {
        [Required]
        public Guid UserId { get; set; }
    }
}
