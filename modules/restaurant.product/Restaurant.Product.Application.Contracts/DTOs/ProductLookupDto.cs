using System;

namespace Restaurant.Products.Dtos
{
    public class ProductLookupDto
    {
        public Guid Id { get; set; }
        public string Name { get; set; }
        public string Code { get; set; }
        public decimal Price { get; set; }
    }
}
