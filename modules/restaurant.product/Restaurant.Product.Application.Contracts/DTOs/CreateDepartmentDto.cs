using System.ComponentModel.DataAnnotations;

namespace Restaurant.Products.Dtos
{
    public class CreateDepartmentDto
    {
        [Required]
        [StringLength(100)]
        public string Name { get; set; } = string.Empty;

        public int DisplayOrder { get; set; } = 0;
    }
}
