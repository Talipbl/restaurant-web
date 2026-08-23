using System.ComponentModel.DataAnnotations;

namespace Restaurant.Products.Dtos
{
    public class UpdateDepartmentDto
    {
        [Required]
        [StringLength(100)]
        public string Name { get; set; } = string.Empty;

        public int DisplayOrder { get; set; }
    }
}
