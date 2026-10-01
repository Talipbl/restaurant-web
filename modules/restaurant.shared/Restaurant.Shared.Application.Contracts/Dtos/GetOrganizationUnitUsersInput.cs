using System;
using Volo.Abp.Application.Dtos;

namespace Restaurant.Shared.Samples.Dtos
{
    public class GetOrganizationUnitUsersInput : PagedAndSortedResultRequestDto
    {
        public Guid OrganizationUnitId { get; set; }

        public string? Filter { get; set; }
    }
}
