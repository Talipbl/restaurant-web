using System;

namespace Restaurant.Products.Dtos
{
    public class ProductCategoryLookupDto
    {
        public Guid Id { get; set; }
        public string Name { get; set; }
        public string Code { get; set; }
    }
}
