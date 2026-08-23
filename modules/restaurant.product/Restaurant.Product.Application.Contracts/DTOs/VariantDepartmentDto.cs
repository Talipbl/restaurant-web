using System;

namespace Restaurant.Products.Dtos
{
    public class VariantDepartmentDto
    {
        public Guid ProductVariantId { get; set; }

        public Guid? DepartmentId { get; set; }

        public string? DepartmentName { get; set; }
    }
}
