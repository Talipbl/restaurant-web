using System;
using Volo.Abp.Application.Dtos;

namespace Restaurant.Shared.Samples.Dtos
{
    public class OrganizationUnitUserDto : EntityDto<Guid>
    {
        public string UserName { get; set; } = string.Empty;

        public string Name { get; set; } = string.Empty;

        public string Surname { get; set; } = string.Empty;

        public string Email { get; set; } = string.Empty;

        public string PhoneNumber { get; set; } = string.Empty;

        public DateTime CreationTime { get; set; }
    }
}
