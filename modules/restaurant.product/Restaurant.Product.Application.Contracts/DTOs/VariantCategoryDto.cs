using System;

namespace Restaurant.Products.Dtos
{
    public class VariantCategoryDto
    {
        public Guid ProductVariantId { get; set; }

        public Guid CategoryId { get; set; }

        public string CategoryName { get; set; } = string.Empty;
    }
}
