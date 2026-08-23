using System.ComponentModel.DataAnnotations;

namespace Restaurant.Shared.Dtos
{
    public class UpdateBranchDaySettingsDto
    {
        [Range(0, 23)]
        public int DayStartHour { get; set; }
    }
}
