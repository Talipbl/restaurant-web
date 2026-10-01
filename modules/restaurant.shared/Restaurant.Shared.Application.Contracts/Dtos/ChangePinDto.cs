using System.ComponentModel.DataAnnotations;

namespace Restaurant.Shared.Dtos
{
    public class ChangePinDto
    {
        [Required]
        [RegularExpression("^[0-9]{4}$")]
        public string CurrentPin { get; set; } = string.Empty;

        [Required]
        [RegularExpression("^[0-9]{4}$")]
        public string NewPin { get; set; } = string.Empty;
    }
}
