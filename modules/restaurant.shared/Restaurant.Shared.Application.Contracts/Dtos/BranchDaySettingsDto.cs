using System;

namespace Restaurant.Shared.Dtos
{
    public class BranchDaySettingsDto
    {
        public Guid OrganizationUnitId { get; set; }

        public int DayStartHour { get; set; }
    }
}
