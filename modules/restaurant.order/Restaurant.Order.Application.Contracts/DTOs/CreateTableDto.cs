using System.ComponentModel.DataAnnotations;

namespace Restaurant.Order.Dtos
{
    public class CreateTableDto
    {
        [Required]
        [StringLength(TableConsts.MaxNumberLength)]
        public string Number { get; set; }
    }
}
