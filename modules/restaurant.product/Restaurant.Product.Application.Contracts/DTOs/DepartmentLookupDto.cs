using System;

namespace Restaurant.Products.Dtos
{
    public class DepartmentLookupDto
    {
        public Guid Id { get; set; }

        public string Name { get; set; } = string.Empty;
    }
}
