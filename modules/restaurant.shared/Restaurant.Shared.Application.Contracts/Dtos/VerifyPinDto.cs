using System.ComponentModel.DataAnnotations;

namespace Restaurant.Shared.Dtos
{
    public class VerifyPinDto
    {
        [Required]
        [RegularExpression("^[0-9]{4}$")]
        public string Pin { get; set; } = string.Empty;
    }
}
