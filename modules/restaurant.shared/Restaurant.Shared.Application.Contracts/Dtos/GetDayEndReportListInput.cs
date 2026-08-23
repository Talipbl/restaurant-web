using System;
using Volo.Abp.Application.Dtos;

namespace Restaurant.Shared.Dtos
{
    public class GetDayEndReportListInput : PagedAndSortedResultRequestDto
    {
        public Guid? OrganizationUnitId { get; set; }

        public DateOnly? FromBusinessDate { get; set; }

        public DateOnly? ToBusinessDate { get; set; }
    }
}
