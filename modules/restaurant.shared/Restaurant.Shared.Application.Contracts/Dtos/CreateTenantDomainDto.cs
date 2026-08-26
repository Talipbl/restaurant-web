using System;
using System.ComponentModel.DataAnnotations;
using Restaurant.Shared.MultiTenancy;

namespace Restaurant.Shared.Dtos
{
    public class CreateTenantDomainDto
    {
        [Required]
        public Guid TenantId { get; set; }

        [Required]
        [StringLength(TenantDomainConsts.MaxHostnameLength)]
        public string Hostname { get; set; } = string.Empty;
    }
}
