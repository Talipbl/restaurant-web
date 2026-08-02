using System.ComponentModel.DataAnnotations;

namespace Restaurant.Order.DTOs
{
    public class UpdateTableDto
    {
        [Required]
        [StringLength(TableConsts.MaxNumberLength)]
        public string Number { get; set; }
    }
}
