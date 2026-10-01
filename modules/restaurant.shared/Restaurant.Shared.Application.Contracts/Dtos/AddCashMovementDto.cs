using System.ComponentModel.DataAnnotations;

namespace Restaurant.Shared.Dtos
{
    public class AddCashMovementDto
    {
        public int Type { get; set; }

        [Range(0.01, double.MaxValue)]
        public decimal Amount { get; set; }

        [Required]
        [StringLength(500)]
        public string Description { get; set; } = string.Empty;
    }
}
